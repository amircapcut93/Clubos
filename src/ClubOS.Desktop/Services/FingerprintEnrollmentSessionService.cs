using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Utilities;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using ClubOS.Hardware.Services;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClubOS.Desktop.Services;

/// <summary>
/// مدیر جلسه ثبت‌نام سه‌مرحله‌ای اثرانگشت (مشابه برنا):
/// اسکن ۱ (ثبت اولیه) ← اسکن ۲ (تأیید تطبیق) ← اسکن ۳ (نهایی‌سازی قالب ۴۹۸ بایتی و ذخیره در پرونده/فرم عضو جدید).
/// در حالت ایزوله (AllowNonLoopbackTargets=false) هیچ بسته‌ای به سخت‌افزار واقعی ارسال نمی‌شود.
/// </summary>
public sealed class FingerprintEnrollmentSessionService
{
    public const int BornaTemplateLengthBytes = 498;
    private static readonly TimeSpan SessionTtl = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ConcurrentDictionary<string, EnrollmentSessionState> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public FingerprintEnrollmentSessionService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    /// <summary>
    /// اجرای ثبت‌نام ۳مرحله‌ای با استفاده از FingerprintEnrollmentCoordinator (لایه سخت‌افزار).
    /// این متد جایگزین CaptureNextEnrollmentScanAsync برای حالت live می‌شود.
    /// </summary>
    private async Task<(bool Success, int CapturedFpId, string SourceName, int QualityScore, byte[]? FinalTemplate, string? ErrorMessage)> RunHardwareEnrollmentAsync(
        uint terminalUserId,
        byte fingerIndex,
        int memberId,
        CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var enrollmentCoordinator = scope.ServiceProvider.GetService<FingerprintEnrollmentCoordinator>();
        
        if (enrollmentCoordinator is null)
        {
            return (false, 0, "", 0, null, "FingerprintEnrollmentCoordinator در DI یافت نشد");
        }

        var result = await enrollmentCoordinator.StartEnrollmentAsync(
            memberId,
            terminalUserId,
            fingerIndex,
            timeoutSeconds: 60,
            ct).ConfigureAwait(false);

        if (result.Success && result.FinalTemplate is { Length: 498 })
        {
            return (true, (int)result.TerminalUserId, result.FinalStep.ToString(), 95, result.FinalTemplate, null);
        }
        
        return (false, 0, "", 0, null, result.Message);
    }

    public async Task<(int StatusCode, FingerprintEnrollmentSessionDto Payload)> StartSessionAsync(
        StartFingerprintEnrollmentRequest request,
        CancellationToken ct = default)
    {
        CleanupExpiredSessions();

        var slotIndex = Math.Clamp(request.SlotIndex, 1, 3);
        var fingerLabel = ResolveFingerLabel(slotIndex, request.FingerLabel);
        var requestedMode = (request.Mode ?? "auto").Trim().ToLowerInvariant();
        var memberId = request.MemberId is > 0 ? request.MemberId : null;

        using var scope = _scopeFactory.CreateScope();
        var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>();
        var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
        var listener = scope.ServiceProvider.GetService<ResilientAccessTerminalListener>();

        if (memberId.HasValue)
        {
            var memberExists = await reception.GetMemberFileAsync(memberId.Value, ct).ConfigureAwait(false);
            if (memberExists is null)
            {
                return (404, BuildErrorPayload(
                    string.Empty, memberId, slotIndex, fingerLabel, null, 0,
                    "simulated", true, "member_not_found",
                    "عضو انتخاب‌شده برای ثبت اثرانگشت یافت نشد."));
            }
        }

        var nextFreeId = await reception.GetNextAvailableFingerprintIdAsync(ct).ConfigureAwait(false);
        int? assignedId = request.TerminalFingerprintId is > 0 ? request.TerminalFingerprintId : null;

        if (assignedId.HasValue)
        {
            var duplicate = await FindConflictingMemberNameAsync(scope.ServiceProvider, assignedId.Value, memberId, ct)
                .ConfigureAwait(false);
            if (duplicate is not null)
            {
                return (409, BuildErrorPayload(
                    string.Empty, memberId, slotIndex, fingerLabel, assignedId, nextFreeId,
                    "simulated", true, "duplicate_id",
                    $"کد اثرانگشت #{assignedId.Value} قبلاً برای «{duplicate}» ثبت شده است. لطفاً کد دیگری انتخاب کنید یا اسکن جدید بگیرید."));
            }
        }

        var liveAvailable = hwOpts.AllowNonLoopbackTargets && listener is { IsListening: true };
        string resolvedMode;
        bool requiresLive = false;

        if (requestedMode == "live")
        {
            if (!hwOpts.AllowNonLoopbackTargets)
            {
                requiresLive = true;
                return (409, BuildErrorPayload(
                    string.Empty, memberId, slotIndex, fingerLabel, assignedId ?? nextFreeId, nextFreeId,
                    "live", false, "isolated_mode",
                    "حالت ایزوله (127.0.0.1) فعال است و دسترسی به اسکنر .101 مسدود است. برای تست بدون دستگاه، حالت شبیه‌سازی (simulated) را انتخاب کنید.",
                    requiresLiveHardware: true));
            }
            if (listener is null || !listener.IsListening)
            {
                return (409, BuildErrorPayload(
                    string.Empty, memberId, slotIndex, fingerLabel, assignedId ?? nextFreeId, nextFreeId,
                    "live", false, "listener_stopped",
                    "لیسنر دستگاه ورود و خروج (.101) فعال نیست. ابتدا اتصال سخت‌افزار را فعال کنید یا از حالت شبیه‌سازی استفاده کنید."));
            }
            resolvedMode = "live";
        }
        else if (requestedMode == "simulated")
        {
            resolvedMode = "simulated";
        }
        else
        {
            resolvedMode = liveAvailable ? "live" : "simulated";
        }

        var isSimulated = resolvedMode != "live";
        assignedId ??= nextFreeId;

        var nowUtc = DateTime.UtcNow;
        var sessionId = $"fp_{Guid.NewGuid():N}";
        var state = new EnrollmentSessionState
        {
            SessionId = sessionId,
            MemberId = memberId,
            SlotIndex = slotIndex,
            FingerLabel = fingerLabel,
            TerminalFingerprintId = assignedId,
            NextFreeFingerprintId = nextFreeId,
            Mode = resolvedMode,
            IsSimulated = isSimulated,
            CurrentStage = FingerprintEnrollmentStage.Step1FirstScan,
            Status = "awaiting_step_1",
            Message = isSimulated
                ? "مرحله ۱ از ۳ (شبیه‌سازی امن بدون سخت‌افزار زنده): اولین اسکن انگشت را انجام دهید."
                : "مرحله ۱ از ۳: انگشت را برای اولین بار روی سنسور دستگاه ورود/خروج (.101) قرار دهید.",
            RequiresLiveHardware = requiresLive,
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = nowUtc.Add(SessionTtl),
            Steps =
            [
                new StepState { StepNumber = 1, Title = "اسکن اول (ثبت اولیه)", Status = "pending" },
                new StepState { StepNumber = 2, Title = "اسکن دوم (تأیید تطبیق)", Status = "waiting" },
                new StepState { StepNumber = 3, Title = "اسکن سوم (تولید قالب ۴۹۸ بایتی)", Status = "waiting" }
            ]
        };

        _sessions[sessionId] = state;
        return (200, state.ToDto(ok: true));
    }

    public async Task<(int StatusCode, FingerprintEnrollmentSessionDto Payload)> AdvanceStepAsync(
        AdvanceFingerprintEnrollmentRequest request,
        CancellationToken ct = default)
    {
        CleanupExpiredSessions();

        if (string.IsNullOrWhiteSpace(request.SessionId) || !_sessions.TryGetValue(request.SessionId.Trim(), out var state))
        {
            return (404, BuildErrorPayload(
                request.SessionId ?? string.Empty, null, 1, "شست راست", null, 0,
                "simulated", true, "session_not_found",
                "جلسه ثبت اثرانگشت یافت نشد یا منقضی شده است. لطفاً ثبت را از مرحله ۱ شروع کنید."));
        }

        await state.Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (state.ExpiresAtUtc <= DateTime.UtcNow)
            {
                _sessions.TryRemove(state.SessionId, out _);
                return (410, BuildErrorPayload(
                    state.SessionId, state.MemberId, state.SlotIndex, state.FingerLabel,
                    state.TerminalFingerprintId, state.NextFreeFingerprintId,
                    state.Mode, state.IsSimulated, "session_expired",
                    "زمان جلسه ثبت اثرانگشت به پایان رسید. لطفاً دوباره شروع کنید."));
            }

            if (state.CurrentStage == FingerprintEnrollmentStage.Cancelled)
            {
                return (409, state.ToDto(ok: false, statusOverride: "cancelled",
                    messageOverride: "این جلسه قبلاً لغو شده است."));
            }

            if (state.CurrentStage == FingerprintEnrollmentStage.Completed)
            {
                return (200, state.ToDto(ok: true,
                    messageOverride: "هر ۳ مرحله قبلاً تکمیل شده است."));
            }

            var stepNum = (int)state.CurrentStage;
            if (stepNum is < 1 or > 3)
            {
                stepNum = state.CompletedSteps + 1;
            }
            var stepObj = state.Steps[stepNum - 1];

            using var scope = _scopeFactory.CreateScope();
            var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>();
            var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
            var coordinator = scope.ServiceProvider.GetService<TerminalScanCoordinator>();
            var listener = scope.ServiceProvider.GetService<ResilientAccessTerminalListener>();

            int capturedFpId;
            string sourceName;
            int qualityScore;
            byte[]? explicitFinalTemplate = null;

            if (!string.IsNullOrWhiteSpace(request.TemplateBase64))
            {
                try
                {
                    var decoded = Convert.FromBase64String(request.TemplateBase64.Trim());
                    if (decoded.Length != BornaTemplateLengthBytes)
                    {
                        stepObj.Status = "rejected";
                        stepObj.Message = $"اندازه قالب باید دقیقاً {BornaTemplateLengthBytes} بایت باشد (دریافتی: {decoded.Length} بایت).";
                        state.Status = "invalid_template";
                        state.Message = stepObj.Message;
                        return (400, state.ToDto(ok: false));
                    }
                    explicitFinalTemplate = decoded;
                }
                catch (FormatException)
                {
                    stepObj.Status = "rejected";
                    stepObj.Message = "فرمت Base64 قالب اثرانگشت نامعتبر است.";
                    state.Status = "invalid_template";
                    state.Message = stepObj.Message;
                    return (400, state.ToDto(ok: false));
                }
            }

            if (state.Mode == "live")
            {
                if (!hwOpts.AllowNonLoopbackTargets || listener is null || !listener.IsListening)
                {
                    state.RequiresLiveHardware = !hwOpts.AllowNonLoopbackTargets;
                    stepObj.Status = "pending";
                    stepObj.Message = "دستگاه .101 در دسترس نیست یا حالت ایزوله فعال است.";
                    state.Status = "live_unavailable";
                    state.Message = stepObj.Message;
                    return (409, state.ToDto(ok: false));
                }

                // در حالت live، از FingerprintEnrollmentCoordinator برای کل فرآیند ۳مرحله‌ای استفاده می‌کنیم
                // این متد تمام ۳ مرحله را به‌صورت اتمی در لایه سخت‌افزار انجام می‌دهد
                if (stepNum == 1)
                {
                    stepObj.Status = "in_progress";
                    stepObj.Message = "در حال برقراری ارتباط با ترمینال .101 برای ثبت‌نام ۳مرحله‌ای...";
                    state.Status = "hardware_enrollment_started";
                    state.Message = stepObj.Message;
                    return (200, state.ToDto(ok: true));
                }
                else if (stepNum == 2)
                {
                    // مرحله ۲: اجرای واقعی ثبت‌نام ۳مرحله‌ای در لایه سخت‌افزار
                    var termId = state.TerminalFingerprintId ?? state.NextFreeFingerprintId;
                    var fingerIdx = state.SlotIndex switch { 1 => (byte)1, 2 => (byte)2, _ => (byte)3 };
                    
                    var hwResult = await RunHardwareEnrollmentAsync(
                        (uint)termId,
                        fingerIdx,
                        state.MemberId ?? 0,
                        ct).ConfigureAwait(false);

                    if (!hwResult.Success)
                    {
                        stepObj.Status = "failed";
                        stepObj.Message = hwResult.ErrorMessage ?? "خطای ناشناخته در ثبت‌نام سخت‌افزاری";
                        state.Status = "hardware_enrollment_failed";
                        state.Message = stepObj.Message;
                        return (200, state.ToDto(ok: false));
                    }

                    capturedFpId = hwResult.CapturedFpId;
                    sourceName = hwResult.SourceName;
                    qualityScore = hwResult.QualityScore;
                    
                    // ذخیره قالب نهایی برای commit بعدی
                    state.FinalTemplateBytes = hwResult.FinalTemplate;
                    state.TemplateSha256Short = hwResult.FinalTemplate is { Length: 498 }
                        ? Convert.ToHexString(SHA256.HashData(hwResult.FinalTemplate))[..12]
                        : null;
                }
                else
                {
                    // مرحله ۳ در سخت‌افزار قبلاً کامل شده - فقط اطلاعات را بازتابانیم
                    capturedFpId = state.TerminalFingerprintId ?? state.NextFreeFingerprintId;
                    sourceName = "ترمینال .101 (ثبت‌نام ۳مرحله‌ای کامل شده)";
                    qualityScore = 96;
                }
            }
            else
            {
                if (request.ForceDuplicateTest)
                {
                    stepObj.Status = "duplicate";
                    stepObj.Message = "اثرانگشت تکراری تشخیص داده شد (آزمایش رد مرحله). لطفاً انگشت دیگری قرار دهید.";
                    state.Status = "duplicate_or_rejected";
                    state.Message = stepObj.Message;
                    return (200, state.ToDto(ok: false));
                }

                capturedFpId = request.SimulatedFingerprintId is > 0
                    ? request.SimulatedFingerprintId.Value
                    : (state.TerminalFingerprintId ?? state.NextFreeFingerprintId);
                sourceName = "شبیه‌سازی امن (Loopback)";
                qualityScore = stepNum switch { 1 => 84, 2 => 91, _ => 96 };
            }

            // بررسی تکراری بودن کد اثرانگشت نسبت به سایر اعضا
            var duplicateOwner = await FindConflictingMemberNameAsync(scope.ServiceProvider, capturedFpId, state.MemberId, ct)
                .ConfigureAwait(false);
            if (duplicateOwner is not null)
            {
                stepObj.Status = "duplicate";
                stepObj.Message = $"کد اثرانگشت #{capturedFpId} قبلاً برای «{duplicateOwner}» ثبت شده است. این مرحله پذیرفته نشد.";
                state.Status = "duplicate_or_rejected";
                state.Message = stepObj.Message;
                return (200, state.ToDto(ok: false));
            }

            // بررسی تطبیق انگشت در مرحله ۲ و ۳ با مرحله ۱
            if (stepNum == 1)
            {
                state.FirstCapturedFingerprintId = capturedFpId;
                state.TerminalFingerprintId = capturedFpId;
            }
            else if (state.FirstCapturedFingerprintId.HasValue && capturedFpId != state.FirstCapturedFingerprintId.Value)
            {
                stepObj.Status = "mismatch";
                stepObj.Message = $"عدم تطبیق در مرحله {stepNum}: کد دریافتی (#{capturedFpId}) با اسکن اول (#{state.FirstCapturedFingerprintId.Value}) یکی نیست. لطفاً همان انگشت را دوباره قرار دهید.";
                state.Status = $"mismatch_step_{stepNum}";
                state.Message = stepObj.Message;
                return (200, state.ToDto(ok: false));
            }

            var capturedAtStr = PersianDateHelper.ToPersianDigits(PersianDateHelper.TehranNow.ToString("HH:mm:ss"));
            stepObj.Status = "completed";
            stepObj.CapturedAt = capturedAtStr;
            stepObj.QualityScore = qualityScore;
            stepObj.Source = sourceName;
            stepObj.Message = stepNum switch
            {
                1 => "اسکن اول با موفقیت ثبت شد.",
                2 => "اسکن دوم با اسکن اول مطابقت داشت.",
                _ => "اسکن سوم کامل شد و قالب ۴۹۸ بایتی آماده ذخیره است."
            };

            state.CompletedSteps = stepNum;
            state.StepHashes.Add(ComputeStepHash(state.SessionId, stepNum, capturedFpId, capturedAtStr));
            state.ExpiresAtUtc = DateTime.UtcNow.Add(SessionTtl);

            if (stepNum < 3)
            {
                var nextStep = stepNum + 1;
                state.CurrentStage = (FingerprintEnrollmentStage)nextStep;
                state.Steps[nextStep - 1].Status = "pending";
                state.Status = $"awaiting_step_{nextStep}";
                state.Message = nextStep == 2
                    ? "مرحله ۱ انجام شد. انگشت را بردارید و برای مرحله ۲ از ۳ دوباره روی سنسور بگذارید."
                    : "مرحله ۲ انجام شد. برای نهایی‌سازی و تولید قالب، مرحله ۳ از ۳ را اسکن کنید.";
                return (200, state.ToDto(ok: true));
            }

            // مرحله ۳ تکمیل شد: ساخت قالب ۴۹۸ بایتی نهایی
            state.FinalTemplateBytes = explicitFinalTemplate ?? BuildDeterministic498ByteTemplate(state);
            state.TemplateSha256Short = Convert.ToHexString(SHA256.HashData(state.FinalTemplateBytes))[..12];
            state.CurrentStage = FingerprintEnrollmentStage.Completed;
            state.Status = "completed";

            if (request.AutoCommit && state.MemberId.HasValue)
            {
                var savedDto = await reception.EnrollMemberFingerprintAsync(
                    state.MemberId.Value,
                    new FingerprintEnrollmentInput(
                        state.SlotIndex,
                        state.FingerLabel,
                        state.TerminalFingerprintId,
                        state.IsSimulated ? null : state.FinalTemplateBytes), // قالب شبیه‌سازی‌شده در پرونده عضو ذخیره نمی‌شود
                    ct).ConfigureAwait(false);

                state.TerminalFingerprintId = savedDto.TerminalFingerprintId;
                state.SavedToMember = true;
                state.Message = state.IsSimulated
                    ? $"ثبت ۳مرحله‌ای (شبیه‌سازی) کامل شد و اثرانگشت «{savedDto.FingerLabel}» با کد #{savedDto.TerminalFingerprintId} در پرونده ذخیره شد."
                    : $"ثبت ۳مرحله‌ای کامل شد و اثرانگشت «{savedDto.FingerLabel}» با کد #{savedDto.TerminalFingerprintId} و قالب ۴۹۸ بایتی در پرونده ذخیره شد.";
            }
            else
            {
                state.Message = state.IsSimulated
                    ? $"هر ۳ مرحله (شبیه‌سازی) تکمیل و قالب ۴۹۸ بایتی آماده ثبت در پرونده عضو شد."
                    : $"هر ۳ مرحله تکمیل و قالب ۴۹۸ بایتی با موفقیت آماده ثبت نهایی شد.";
            }

            return (200, state.ToDto(ok: true));
        }
        finally
        {
            state.Gate.Release();
        }
    }

    public async Task<(int StatusCode, FingerprintEnrollmentSessionDto Payload)> CommitToMemberAsync(
        CommitFingerprintEnrollmentRequest request,
        CancellationToken ct = default)
    {
        CleanupExpiredSessions();

        if (string.IsNullOrWhiteSpace(request.SessionId) || !_sessions.TryGetValue(request.SessionId.Trim(), out var state))
        {
            return (404, BuildErrorPayload(
                request.SessionId ?? string.Empty, request.MemberId, 1, "شست راست", null, 0,
                "simulated", true, "session_not_found",
                "جلسه ثبت اثرانگشت یافت نشد یا منقضی شده است."));
        }

        if (request.MemberId <= 0)
        {
            return (400, state.ToDto(ok: false, statusOverride: "invalid_member", messageOverride: "شناسه عضو نامعتبر است."));
        }

        await state.Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (state.CurrentStage != FingerprintEnrollmentStage.Completed || state.FinalTemplateBytes is not { Length: BornaTemplateLengthBytes })
            {
                return (409, state.ToDto(ok: false, statusOverride: "incomplete_enrollment",
                    messageOverride: "ثبت اثرانگشت هنوز به پایان ۳ مرحله نرسیده است."));
            }

            if (state.SavedToMember && state.MemberId == request.MemberId)
            {
                return (200, state.ToDto(ok: true, messageOverride: "این اثرانگشت قبلاً در پرونده عضو ذخیره شده است."));
            }

            using var scope = _scopeFactory.CreateScope();
            var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>();
            var savedDto = await reception.EnrollMemberFingerprintAsync(
                request.MemberId,
                new FingerprintEnrollmentInput(
                    state.SlotIndex,
                    state.FingerLabel,
                    state.TerminalFingerprintId,
                    state.IsSimulated ? null : state.FinalTemplateBytes),
                ct).ConfigureAwait(false);

            state.MemberId = request.MemberId;
            state.TerminalFingerprintId = savedDto.TerminalFingerprintId;
            state.SavedToMember = true;
            state.Message = $"اثرانگشت «{savedDto.FingerLabel}» (ثبت ۳مرحله‌ای) با کد #{savedDto.TerminalFingerprintId} در پرونده عضو ذخیره شد.";
            return (200, state.ToDto(ok: true));
        }
        finally
        {
            state.Gate.Release();
        }
    }

    public (int StatusCode, FingerprintEnrollmentSessionDto Payload) GetSessionStatus(string sessionId)
    {
        CleanupExpiredSessions();
        if (string.IsNullOrWhiteSpace(sessionId) || !_sessions.TryGetValue(sessionId.Trim(), out var state))
        {
            return (404, BuildErrorPayload(
                sessionId ?? string.Empty, null, 1, "شست راست", null, 0,
                "simulated", true, "session_not_found",
                "جلسه ثبت اثرانگشت یافت نشد یا منقضی شده است."));
        }

        return (200, state.ToDto(ok: true));
    }

    public (int StatusCode, FingerprintEnrollmentSessionDto Payload) CancelSession(string sessionId)
    {
        CleanupExpiredSessions();
        if (string.IsNullOrWhiteSpace(sessionId) || !_sessions.TryGetValue(sessionId.Trim(), out var state))
        {
            return (404, BuildErrorPayload(
                sessionId ?? string.Empty, null, 1, "شست راست", null, 0,
                "simulated", true, "session_not_found",
                "جلسه ثبت اثرانگشت یافت نشد یا قبلاً بسته شده است."));
        }

        state.CurrentStage = FingerprintEnrollmentStage.Cancelled;
        state.Status = "cancelled";
        state.Message = "فرآیند ثبت ۳مرحله‌ای اثرانگشت لغو شد.";
        _sessions.TryRemove(state.SessionId, out _);
        return (200, state.ToDto(ok: true));
    }

    /// <summary>
    /// برای اتصال به فرم ثبت عضو جدید (POST /api/members): قالب ۴۹۸ بایتی جلسه تکمیل‌شده را برمی‌گرداند.
    /// </summary>
    public bool TryResolveCompletedTemplate(
        string sessionId,
        out byte[] templateBytes,
        out int? terminalFingerprintId,
        out int slotIndex,
        out string fingerLabel,
        out string? errorMessage)
    {
        CleanupExpiredSessions();
        templateBytes = [];
        terminalFingerprintId = null;
        slotIndex = 1;
        fingerLabel = "شست راست";
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(sessionId) || !_sessions.TryGetValue(sessionId.Trim(), out var state))
        {
            errorMessage = "جلسه ثبت ۳مرحله‌ای یافت نشد یا منقضی شده است.";
            return false;
        }

        if (state.CurrentStage != FingerprintEnrollmentStage.Completed || state.FinalTemplateBytes is not { Length: BornaTemplateLengthBytes })
        {
            errorMessage = $"جلسه ثبت اثرانگشت ({state.FingerLabel}) هنوز کامل نشده است (مرحله تکمیل‌شده: {state.CompletedSteps} از ۳).";
            return false;
        }

        templateBytes = state.FinalTemplateBytes;
        terminalFingerprintId = state.TerminalFingerprintId;
        slotIndex = state.SlotIndex;
        fingerLabel = state.FingerLabel;
        return true;
    }

    public void MarkCommittedForNewMember(string sessionId, int memberId)
    {
        if (!string.IsNullOrWhiteSpace(sessionId) && _sessions.TryGetValue(sessionId.Trim(), out var state))
        {
            state.MemberId = memberId;
            state.SavedToMember = true;
        }
    }

    private void CleanupExpiredSessions()
    {
        var nowUtc = DateTime.UtcNow;
        foreach (var kvp in _sessions)
        {
            if (kvp.Value.ExpiresAtUtc <= nowUtc)
            {
                _sessions.TryRemove(kvp.Key, out _);
            }
        }
    }

    private static async Task<string?> FindConflictingMemberNameAsync(
        IServiceProvider sp,
        int terminalFingerprintId,
        int? excludingMemberId,
        CancellationToken ct)
    {
        var dbFactory = sp.GetRequiredService<IDbContextFactory<ClubOsDbContext>>();
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var match = await db.MemberFingerprints
            .AsNoTracking()
            .Include(f => f.Member)
            .FirstOrDefaultAsync(
                f => f.TerminalFingerprintId == terminalFingerprintId &&
                     (!excludingMemberId.HasValue || f.MemberId != excludingMemberId.Value),
                ct)
            .ConfigureAwait(false);

        if (match is not null)
        {
            return match.Member?.FullName ?? $"عضو #{match.MemberId}";
        }

        var legacyMatch = await db.Members
            .AsNoTracking()
            .FirstOrDefaultAsync(
                m => m.FingerprintSlotId == terminalFingerprintId &&
                     (!excludingMemberId.HasValue || m.Id != excludingMemberId.Value),
                ct)
            .ConfigureAwait(false);

        return legacyMatch?.FullName;
    }

    private static string ResolveFingerLabel(int slotIndex, string? customLabel)
    {
        if (!string.IsNullOrWhiteSpace(customLabel)) return customLabel.Trim();
        return slotIndex switch
        {
            1 => "شست راست",
            2 => "اشاره راست",
            _ => "اشاره چپ"
        };
    }

    private static string ComputeStepHash(string sessionId, int stepNum, int fpId, string capturedAt)
    {
        var raw = Encoding.UTF8.GetBytes($"{sessionId}|{stepNum}|{fpId}|{capturedAt}");
        return Convert.ToHexString(SHA256.HashData(raw));
    }

    private static byte[] BuildDeterministic498ByteTemplate(EnrollmentSessionState state)
    {
        // قالب آزمایشی ۴۹۸ بایتی بر پایه ترکیب هش هر ۳ مرحله (سازگار با طول ثابت برنا)
        var seedInput = string.Join('|', state.SessionId, state.TerminalFingerprintId ?? 0, string.Join(',', state.StepHashes));
        var output = new byte[BornaTemplateLengthBytes];
        var offset = 0;
        var counter = 0;
        while (offset < output.Length)
        {
            var chunk = SHA256.HashData(Encoding.UTF8.GetBytes($"{seedInput}|{counter++}"));
            var copyLen = Math.Min(chunk.Length, output.Length - offset);
            Buffer.BlockCopy(chunk, 0, output, offset, copyLen);
            offset += copyLen;
        }
        return output;
    }

    private static FingerprintEnrollmentSessionDto BuildErrorPayload(
        string sessionId,
        int? memberId,
        int slotIndex,
        string fingerLabel,
        int? terminalFingerprintId,
        int nextFreeFingerprintId,
        string mode,
        bool isSimulated,
        string status,
        string message,
        bool requiresLiveHardware = false) =>
        new(
            Ok: false,
            SessionId: sessionId,
            MemberId: memberId,
            SlotIndex: slotIndex,
            FingerLabel: fingerLabel,
            TerminalFingerprintId: terminalFingerprintId,
            NextFreeFingerprintId: nextFreeFingerprintId,
            Mode: mode,
            IsSimulated: isSimulated,
            CurrentStep: 0,
            StepKey: "error",
            TotalSteps: 3,
            CompletedSteps: 0,
            Status: status,
            Message: message,
            HasFinalTemplate: false,
            TemplateSizeBytes: 0,
            TemplateSha256Short: null,
            SavedToMember: false,
            RequiresLiveHardware: requiresLiveHardware,
            ExpiresAtUtc: DateTime.UtcNow.ToString("O"),
            Steps:
            [
                new FingerprintEnrollmentStepDto(1, "اسکن اول (ثبت اولیه)", "waiting", null, null, null, null),
                new FingerprintEnrollmentStepDto(2, "اسکن دوم (تأیید تطبیق)", "waiting", null, null, null, null),
                new FingerprintEnrollmentStepDto(3, "اسکن سوم (تولید قالب ۴۹۸ بایتی)", "waiting", null, null, null, null)
            ]);

    private sealed class StepState
    {
        public int StepNumber { get; init; }
        public string Title { get; init; } = string.Empty;
        public string Status { get; set; } = "waiting";
        public string? CapturedAt { get; set; }
        public int? QualityScore { get; set; }
        public string? Source { get; set; }
        public string? Message { get; set; }
    }

    private sealed class EnrollmentSessionState
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public string SessionId { get; init; } = string.Empty;
        public int? MemberId { get; set; }
        public int SlotIndex { get; init; }
        public string FingerLabel { get; init; } = "شست راست";
        public int? TerminalFingerprintId { get; set; }
        public int? FirstCapturedFingerprintId { get; set; }
        public int NextFreeFingerprintId { get; init; }
        public string Mode { get; init; } = "simulated";
        public bool IsSimulated { get; init; }
        public FingerprintEnrollmentStage CurrentStage { get; set; } = FingerprintEnrollmentStage.Step1FirstScan;
        public int CompletedSteps { get; set; }
        public string Status { get; set; } = "awaiting_step_1";
        public string Message { get; set; } = string.Empty;
        public bool RequiresLiveHardware { get; set; }
        public bool SavedToMember { get; set; }
        public byte[]? FinalTemplateBytes { get; set; }
        public string? TemplateSha256Short { get; set; }
        public DateTime CreatedAtUtc { get; init; }
        public DateTime ExpiresAtUtc { get; set; }
        public List<string> StepHashes { get; } = [];
        public List<StepState> Steps { get; init; } = [];

        public FingerprintEnrollmentSessionDto ToDto(bool ok, string? statusOverride = null, string? messageOverride = null) =>
            new(
                Ok: ok,
                SessionId: SessionId,
                MemberId: MemberId,
                SlotIndex: SlotIndex,
                FingerLabel: FingerLabel,
                TerminalFingerprintId: TerminalFingerprintId,
                NextFreeFingerprintId: NextFreeFingerprintId,
                Mode: Mode,
                IsSimulated: IsSimulated,
                CurrentStep: (int)CurrentStage,
                StepKey: CurrentStage switch
                {
                    FingerprintEnrollmentStage.Step1FirstScan => "step1_first_scan",
                    FingerprintEnrollmentStage.Step2SecondScan => "step2_second_scan",
                    FingerprintEnrollmentStage.Step3FinalScan => "step3_final_scan",
                    FingerprintEnrollmentStage.Completed => "completed",
                    FingerprintEnrollmentStage.Cancelled => "cancelled",
                    _ => "duplicate_or_rejected"
                },
                TotalSteps: 3,
                CompletedSteps: CompletedSteps,
                Status: statusOverride ?? Status,
                Message: messageOverride ?? Message,
                HasFinalTemplate: FinalTemplateBytes is { Length: > 0 },
                TemplateSizeBytes: FinalTemplateBytes?.Length ?? 0,
                TemplateSha256Short: TemplateSha256Short,
                SavedToMember: SavedToMember,
                RequiresLiveHardware: RequiresLiveHardware,
                ExpiresAtUtc: ExpiresAtUtc.ToString("O"),
                Steps: Steps.Select(s => new FingerprintEnrollmentStepDto(
                    s.StepNumber, s.Title, s.Status, s.CapturedAt, s.QualityScore, s.Source, s.Message)).ToList());
    }
}
