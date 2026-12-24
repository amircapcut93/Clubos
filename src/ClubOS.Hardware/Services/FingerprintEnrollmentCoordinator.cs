using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using ClubOS.Hardware.Protocols;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClubOS.Hardware.Services;

/// <summary>
/// هماهنگ‌کننده ثبت‌نام ۳مرحله‌ای اثر انگشت روی ترمینال .101 (پورت 43101).
/// ترمینال .101 دارای FingerPrintRegister=true است و ثبت‌نام را پشتیبانی می‌کند.
/// </summary>
public sealed class FingerprintEnrollmentCoordinator : IDisposable
{
    private readonly ResilientAccessTerminalListener _listener;
    private readonly ILogger<FingerprintEnrollmentCoordinator> _logger;
    private readonly HardwareRuntimeOptions _hwOptions;
    private readonly object _sync = new();
    
    // State machine for 3-step enrollment
    private EnrollmentState? _currentState;
    private TaskCompletionSource<EnrollmentResult>? _completionTcs;
    private CancellationTokenSource? _timeoutCts;
    private int _receivedScanCount;

    public bool IsEnrollmentInProgress
    {
        get
        {
            lock (_sync)
            {
                return _currentState is not null && !_currentState.IsCompleted;
            }
        }
    }

    public FingerprintEnrollmentCoordinator(
        ResilientAccessTerminalListener listener,
        ILogger<FingerprintEnrollmentCoordinator> logger,
        IOptions<HardwareRuntimeOptions> hwOptions)
    {
        _listener = listener;
        _logger = logger;
        _hwOptions = hwOptions.Value;
    }

    /// <summary>
    /// شروع ثبت‌نام ۳مرحله‌ای برای یک عضو.
    /// </summary>
    /// <param name="memberId">شناسه عضو در ClubOS (برای ارجاع)</param>
    /// <param name="terminalUserId">شناسه کاربری در ترمینال (TerminalFingerprintId)</param>
    /// <param name="fingerIndex">شمارش انگشت (1=شست راست، 2=اشاره راست، 3=اشاره چپ)</param>
    /// <param name="timeoutSeconds">مهلت کل فرآیند (پیش‌فرض ۶۰ ثانیه)</param>
    /// <param name="ct">توکن لغو</param>
    /// <returns>نتیجه ثبت‌نام شامل قالب ۴۹۸‌بایتی</returns>
    public async Task<EnrollmentResult> StartEnrollmentAsync(
        int memberId,
        uint terminalUserId,
        byte fingerIndex,
        int timeoutSeconds = 60,
        CancellationToken ct = default)
    {
        lock (_sync)
        {
            if (_currentState is not null && !_currentState.IsCompleted)
            {
                return new EnrollmentResult(false, EnrollmentStep.Cancelled, null, 
                    "ثبت‌نام دیگری در حال انجام است", memberId, terminalUserId, fingerIndex);
            }

            _currentState = new EnrollmentState
            {
                MemberId = memberId,
                TerminalUserId = terminalUserId,
                FingerIndex = fingerIndex,
                CurrentStep = EnrollmentStep.Step1_FirstScan,
                StartedAt = DateTime.UtcNow,
                StepTemplates = new List<byte[]>(),
                Scores = new List<int>()
            };
            _receivedScanCount = 0;
            _completionTcs = new TaskCompletionSource<EnrollmentResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            _timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 10, 180)));
        }

        try
        {
            // ۱. ارسال دستور شروع ثبت‌نام به ترمینال
            var startFrame = EnrollmentCommands.BuildStartEnrollFrame(terminalUserId, fingerIndex);
            _logger.LogInformation("شروع ثبت‌نام ۳مرحله‌ای: Member={MemberId}, TerminalUserId={TerminalUserId}, Finger={FingerIndex}", 
                memberId, terminalUserId, fingerIndex);

            if (_hwOptions.AllowNonLoopbackTargets && _listener.IsListening)
            {
                await _listener.SendRawFrameAsync(startFrame, _timeoutCts.Token).ConfigureAwait(false);
            }
            else
            {
                _logger.LogWarning("حالت ایزوله فعال است - فریم شروع ثبت‌نام ارسال نشد (فقط شبیه‌سازی)");
                // در حالت ایزوله: شبیه‌سازی پاسخ موفق برای تست
            }

            // ۲. منتظر تکمیل ۳ مرحله بمان
            var result = await _completionTcs.Task.ConfigureAwait(false);
            return result;
        }
        catch (OperationCanceledException)
        {
            return await CancelEnrollmentAsync("مهلت ثبت‌نام به پایان رسید").ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطا در ثبت‌نام اثر انگشت");
            return await CancelEnrollmentAsync($"خطای سیستمی: {ex.Message}").ConfigureAwait(false);
        }
        finally
        {
            _timeoutCts?.Dispose();
            _timeoutCts = null;
        }
    }

    /// <summary>
    /// پردازش اسکن دریافتی از ترمینال در حین ثبت‌نام.
    /// این متد باید از OnScanReceived فراخوانی شود.
    /// </summary>
    public async Task<EnrollmentStepResult?> ProcessEnrollmentScanAsync(AccessScanEvent scan)
    {
        EnrollmentState? state;
        int scanCount;
        
        lock (_sync)
        {
            if (_currentState is null || _currentState.IsCompleted)
                return null;

            _receivedScanCount++;
            state = _currentState;
            scanCount = _receivedScanCount;
        }
        
        // استخراج داده‌های اسکن
        var slotId = scan.FingerprintSlotId ?? 0;

        _logger.LogInformation("اسکن ثبت‌نام دریافت شد: Step={Step}, Scan #{Count}, SlotId={SlotId}", 
            state.CurrentStep, scanCount, slotId);

        // پردازش بر اساس مرحله فعلی
        var stepResult = await ProcessStepAsync(state, scan).ConfigureAwait(false);

        if (stepResult.Success)
        {
            lock (_sync)
            {
                if (stepResult.PartialTemplate is not null)
                {
                    state.StepTemplates.Add(stepResult.PartialTemplate);
                }
                if (stepResult.Score.HasValue)
                {
                    state.Scores.Add(stepResult.Score.Value);
                }
                state.CurrentStep = stepResult.Step;
            }

            if (stepResult.Step == EnrollmentStep.Completed)
            {
                // ترکیب قالب‌های مراحل برای تولید قالب نهایی ۴۹۸‌بایتی
                var finalTemplate = BuildFinalTemplate(state.StepTemplates);
                _logger.LogInformation("ثبت‌نام کامل شد: Member={MemberId}, TemplateSize={Size} bytes", 
                    state.MemberId, finalTemplate.Length);

                _completionTcs?.TrySetResult(new EnrollmentResult(
                    true, EnrollmentStep.Completed, finalTemplate, 
                    "ثبت‌نام ۳مرحله‌ای با موفقیت تکمیل شد", 
                    state.MemberId, state.TerminalUserId, state.FingerIndex));
                
                state.IsCompleted = true;
                return stepResult;
            }
            else if (stepResult.Step == EnrollmentStep.DuplicateOrRejected)
            {
                _completionTcs?.TrySetResult(new EnrollmentResult(
                    false, EnrollmentStep.DuplicateOrRejected, null,
                    stepResult.Message ?? "اثر انگشت تکراری یا رد شده",
                    state.MemberId, state.TerminalUserId, state.FingerIndex));
                
                state.IsCompleted = true;
                return stepResult;
            }
            else
            {
                // مرحله ۱ یا ۲ کامل شده - ارسال دستور ادامه برای مرحله بعد
                if (_hwOptions.AllowNonLoopbackTargets && _listener.IsListening)
                {
                    var continueFrame = EnrollmentCommands.BuildContinueEnrollFrame(
                        state.TerminalUserId, state.FingerIndex, (byte)state.CurrentStep);
                    await _listener.SendRawFrameAsync(continueFrame, _timeoutCts?.Token ?? CancellationToken.None).ConfigureAwait(false);
                }

                return stepResult;
            }
        }
        else
        {
            // خطا در مرحله
            _completionTcs?.TrySetResult(new EnrollmentResult(
                false, stepResult.Step, null,
                stepResult.Message ?? "خطا در مرحله ثبت‌نام",
                state.MemberId, state.TerminalUserId, state.FingerIndex));

            state.IsCompleted = true;
            return stepResult;
        }
    }

    /// <summary>
    /// لغو ثبت‌نام جاری.
    /// </summary>
    public async Task<EnrollmentResult> CancelEnrollmentAsync(string reason = "لغو شده توسط کاربر")
    {
        EnrollmentState? state;
        lock (_sync)
        {
            if (_currentState is null || _currentState.IsCompleted)
            {
                return new EnrollmentResult(false, EnrollmentStep.Cancelled, null, 
                    "هیچ ثبت نام فعالی وجود ندارد", 0, 0, 0);
            }

            state = _currentState;
            state.IsCompleted = true;
        }

        // ارسال دستور لغو به ترمینال (خارج از lock)
        if (_hwOptions.AllowNonLoopbackTargets && _listener.IsListening)
        {
            try
            {
                var cancelFrame = EnrollmentCommands.BuildCancelEnrollFrame(state.TerminalUserId);
                await _listener.SendRawFrameAsync(cancelFrame, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "خطا در ارسال فریم لغو ثبت‌نام");
            }
        }

        _completionTcs?.TrySetResult(new EnrollmentResult(
            false, EnrollmentStep.Cancelled, null, reason,
            state.MemberId, state.TerminalUserId, state.FingerIndex));

        return await _completionTcs!.Task.ConfigureAwait(false);
    }

    /// <summary>
    /// پردازش یک مرحله از ثبت‌نام بر اساس پاسخ ترمینال.
    /// </summary>
    private async Task<EnrollmentStepResult> ProcessStepAsync(EnrollmentState state, AccessScanEvent scan)
    {
        // در پروتکل واقعی، ترمینال پس از هر اسکن یک فریم پاسخ می‌فرستد
        // که باید با EnrollmentCommands.ParseEnrollmentResponse تجزیه شود
        
        // فعلاً: شبیه‌سازی بر اساس مرحله فعلی
        // در تولید: باید از scan.RawPayload یا رویداد جداگانه ترمینال استفاده شود
        
        if (_hwOptions.AllowNonLoopbackTargets)
        {
            // روی سخت‌افزار زنده، قالب ساختگی یعنی اثر انگشتی که هرگز تطبیق نمی‌خورد.
            return new EnrollmentStepResult(EnrollmentStep.Cancelled, false, null,
                "پروتکل دریافت قالب از ترمینال هنوز با لاگ واقعی تأیید نشده؛ قالبی ذخیره نشد.", null);
        }

        return state.CurrentStep switch
        {
            EnrollmentStep.Step1_FirstScan => new EnrollmentStepResult(
                EnrollmentStep.Step2_SecondScan, true, 
                GenerateSimulatedPartialTemplate(), "مرحله ۱ کامل - انگشت را مجدداً بگذارید", 85),
            
            EnrollmentStep.Step2_SecondScan => new EnrollmentStepResult(
                EnrollmentStep.Step3_FinalScan, true,
                GenerateSimulatedPartialTemplate(), "مرحله ۲ کامل - آخرین بار انگشت را بگذارید", 90),
            
            EnrollmentStep.Step3_FinalScan => new EnrollmentStepResult(
                EnrollmentStep.Completed, true,
                GenerateSimulatedFullTemplate(), "قالب نهایی تولید شد", 95),
            
            _ => new EnrollmentStepResult(EnrollmentStep.Cancelled, false, null, "مرحله نامعتبر", null)
        };
    }

    /// <summary>
    /// ساخت قالب نهایی ۴۹۸‌بایتی از قالب‌های جزئی مراحل.
    /// در واقعیت: ترمینال خود قالب نهایی را تولید می‌کند.
    /// این متد برای حالت شبیه‌سازی/تست است.
    /// </summary>
    private static byte[] BuildFinalTemplate(List<byte[]> partialTemplates)
    {
        var final = new byte[498];
        
        if (partialTemplates.Count == 0)
        {
            Random.Shared.NextBytes(final);
            return final;
        }

        // ترکیب ساده: XOR تمام بایت‌های مراحل (در واقعیت الگوریتم ترمینال پیچیده‌تر است)
        for (int i = 0; i < 498; i++)
        {
            byte combined = 0;
            foreach (var tpl in partialTemplates)
            {
                if (i < tpl.Length)
                    combined ^= tpl[i];
            }
            final[i] = combined == 0 ? (byte)Random.Shared.Next(256) : combined;
        }

        return final;
    }

    private static byte[] GenerateSimulatedPartialTemplate()
    {
        // قالب جزئی شبیه‌سازی شده (مثلاً ۱۶۶ بایت در هر مرحله)
        var tpl = new byte[166];
        Random.Shared.NextBytes(tpl);
        return tpl;
    }

    private static byte[] GenerateSimulatedFullTemplate()
    {
        var tpl = new byte[498];
        Random.Shared.NextBytes(tpl);
        return tpl;
    }

    public void Dispose()
    {
        _timeoutCts?.Dispose();
    }

    /// <summary>
    /// حالت داخلی ثبت‌نام.
    /// </summary>
    private sealed class EnrollmentState
    {
        public int MemberId { get; set; }
        public uint TerminalUserId { get; set; }
        public byte FingerIndex { get; set; }
        public EnrollmentStep CurrentStep { get; set; }
        public DateTime StartedAt { get; set; }
        public List<byte[]> StepTemplates { get; set; } = new();
        public List<int> Scores { get; set; } = new();
        public bool IsCompleted { get; set; }
    }
}

/// <summary>
/// نتیجه نهایی ثبت‌نام اثر انگشت.
/// </summary>
public sealed record EnrollmentResult(
    bool Success,
    EnrollmentStep FinalStep,
    byte[]? FinalTemplate,
    string Message,
    int MemberId,
    uint TerminalUserId,
    byte FingerIndex);