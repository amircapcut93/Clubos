using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Core.Utilities;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using ClubOS.Hardware.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ClubOS.Desktop.Services;

/// <summary>
/// Connects background terminal scans (.101 entry/exit, .102 lockers) to reception check-in/locker logic,
/// supports live fingerprint enrollment capture on .101, and pushes notifications to Reception UI.
/// Also coordinates 3-step fingerprint enrollment with FingerprintEnrollmentCoordinator.
/// </summary>
public sealed class TerminalScanCoordinator : IDisposable
{
    private readonly ResilientAccessTerminalListener _listener;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly HardwareRuntimeOptions _hwOptions;
    private readonly LiveCheckInState _liveCheckInState;
    private readonly ClubOsAlphaWallApiRouter _alphaWallRouter;
    private readonly object _sync = new();
    private bool _attached;
    private TaskCompletionSource<AccessScanEvent>? _pendingEnrollmentTcs;
    private FingerprintEnrollmentCoordinator? _enrollmentCoordinator;

    public AccessScanOutcomeDto? LastOutcome { get; private set; }
    public DateTime? LastOutcomeAtUtc { get; private set; }
    public bool IsWaitingForEnrollmentCapture
    {
        get
        {
            lock (_sync)
            {
                return _pendingEnrollmentTcs is { Task.IsCompleted: false };
            }
        }
    }
    public bool IsEnrollmentInProgress => _enrollmentCoordinator?.IsEnrollmentInProgress ?? false;

    public TerminalScanCoordinator(
        ResilientAccessTerminalListener listener,
        IServiceScopeFactory scopeFactory,
        HardwareRuntimeOptions hwOptions,
        LiveCheckInState liveCheckInState,
        FingerprintEnrollmentCoordinator enrollmentCoordinator,
        ClubOsAlphaWallApiRouter alphaWallRouter)
    {
        _listener = listener;
        _scopeFactory = scopeFactory;
        _hwOptions = hwOptions;
        _liveCheckInState = liveCheckInState;
        _enrollmentCoordinator = enrollmentCoordinator;
        _alphaWallRouter = alphaWallRouter;
    }

    public void Attach()
    {
        lock (_sync)
        {
            if (_attached) return;
            _listener.OnScanReceived += HandleScanAsync;
            _attached = true;
        }
    }

    public async Task<AccessScanEvent?> CaptureNextEnrollmentScanAsync(int timeoutSeconds = 12, CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<AccessScanEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_sync)
        {
            _pendingEnrollmentTcs?.TrySetCanceled();
            _pendingEnrollmentTcs = tcs;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 2, 30)));
        using var reg = timeoutCts.Token.Register(() => tcs.TrySetCanceled());

        try
        {
            return await tcs.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            lock (_sync)
            {
                if (ReferenceEquals(_pendingEnrollmentTcs, tcs))
                {
                    _pendingEnrollmentTcs = null;
                }
            }
        }
    }

    public async Task<AccessScanOutcomeDto> HandleScanManualOrSimulatedAsync(
        AccessScanEvent scan,
        CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>();
        var outcome = await reception.ProcessAccessScanAsync(scan, _hwOptions.AccessTerminal102Port, ct).ConfigureAwait(false);

        LastOutcome = outcome;
        LastOutcomeAtUtc = DateTime.UtcNow;

        _liveCheckInState.Show(new LiveCheckInSheetModel(
            IsAllowed: outcome.Decision.Allowed,
            IsGraceActive: outcome.IsGraceActive,
            MemberId: outcome.MemberId,
            MemberCode: outcome.MemberCode,
            FullName: outcome.FullName,
            PhoneNumber: outcome.PhoneNumber ?? "-",
            FingerprintSlotId: outcome.FingerprintSlotId,
            TerminalName: outcome.TerminalName,
            PlanTitle: outcome.PlanTitle,
            RemainingSessions: outcome.RemainingSessions,
            TotalSessions: outcome.TotalSessions,
            SubscriptionStartDate: outcome.SubscriptionStartDate,
            SubscriptionEndDate: outcome.SubscriptionEndDate,
            DebtAmountIrr: outcome.DebtAmountIrr,
            AssignedLockerNumber: outcome.Decision.LockerNumber > 0 ? outcome.Decision.LockerNumber : null,
            LockerBoardInfo: null,
            ScannedAtLocal: PersianDateHelper.TehranNow,
            TotalGraceDaysHistory: outcome.TotalGraceDaysHistory,
            StatusHeadline: outcome.StatusHeadline,
            AutoDismissSeconds: 6));

        // نوع رویداد از کد تصمیم می‌آید، نه از متن فارسی تیتر (اسکن تکراری قبلاً «ورود تازه» نشان داده می‌شد).
        var actionType = !outcome.Decision.Allowed
            ? "denied"
            : outcome.Decision.BuzzerPattern switch
            {
                BuzzerPattern.SuccessExit => "checkout",
                BuzzerPattern.LockerReopen or BuzzerPattern.DoubleScanCooldown => "reopen",
                _ => "checkin"
            };

        var assignedLocker = outcome.Decision.LockerNumber > 0 ? outcome.Decision.LockerNumber : (int?)null;
        _alphaWallRouter.PublishCheckInEvent(
            ok: outcome.Decision.Allowed,
            memberId: outcome.MemberId,
            lockerNumber: assignedLocker,
            why: outcome.Decision.Allowed ? null : outcome.StatusHeadline,
            source: "terminal",
            actionType: actionType,
            headline: outcome.StatusHeadline,
            memberName: outcome.FullName,
            phone: outcome.PhoneNumber,
            remainingSessions: outcome.RemainingSessions,
            totalSessions: outcome.TotalSessions,
            debtToman: outcome.DebtAmountIrr / 10,
            isGrace: outcome.IsGraceActive);

        _alphaWallRouter.AppendHwLog(
            outcome.Decision.Allowed ? "ok" : "warn",
            outcome.TerminalName,
            string.IsNullOrWhiteSpace(outcome.StatusHeadline)
                ? $"اسکن عضو #{outcome.MemberId}"
                : outcome.StatusHeadline);

        return outcome;
    }

    private async Task<AccessDecisionResponse> HandleScanAsync(AccessScanEvent scan)
    {
        // ۱. اولویت با ثبت‌نام ۳مرحله‌ای (FingerprintEnrollmentCoordinator)
        if (_enrollmentCoordinator is not null && _enrollmentCoordinator.IsEnrollmentInProgress)
        {
            var stepResult = await _enrollmentCoordinator.ProcessEnrollmentScanAsync(scan).ConfigureAwait(false);
            if (stepResult is not null)
            {
                // اسکن مربوط به ثبت‌نام بود؛ تردد ثبت نمی‌شود و گیت باز نمی‌شود.
                _alphaWallRouter.AppendHwLog("warn", scan.DeviceName, "اسکن در حالت ثبت‌نام اثرانگشت (بدون تردد)");
                return new AccessDecisionResponse(false, 0, 0, 0, 0);
            }
        }

        // ۲. ثبت‌نام تک‌مرحله‌ای قدیمی (CaptureNextEnrollmentScanAsync)
        TaskCompletionSource<AccessScanEvent>? enrollmentTcs = null;
        lock (_sync)
        {
            if (_pendingEnrollmentTcs is { Task.IsCompleted: false })
            {
                enrollmentTcs = _pendingEnrollmentTcs;
                _pendingEnrollmentTcs = null;
            }
        }

        if (enrollmentTcs is not null && enrollmentTcs.TrySetResult(scan))
        {
            _alphaWallRouter.AppendHwLog("warn", scan.DeviceName, "اسکن در حالت ثبت‌نام اثرانگشت (بدون تردد)");
            return new AccessDecisionResponse(false, 0, 0, 0, 0);
        }

        // ۳. پردازش معمولی ورود/خروج/کمد
        try
        {
            var outcome = await HandleScanManualOrSimulatedAsync(scan, CancellationToken.None).ConfigureAwait(false);
            return outcome.Decision;
        }
        catch (Exception ex)
        {
            // قبلاً بی‌صدا بلعیده می‌شد: عضو پشت گیت می‌ماند و پذیرش هیچ دلیلی نمی‌دید.
            _alphaWallRouter.AppendHwLog("err", scan.DeviceName, $"اسکن پردازش نشد: {ex.Message}");
            _alphaWallRouter.PublishCheckInEvent(
                ok: false, memberId: null, lockerNumber: null,
                why: "خطای داخلی؛ اتصال دیتابیس را بررسی و ورود را دستی ثبت کنید",
                source: "terminal", actionType: "denied", headline: "اسکن پردازش نشد", memberName: scan.DeviceName);
            return new AccessDecisionResponse(false, 0, 0, 0, 0);
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _pendingEnrollmentTcs?.TrySetCanceled();
            _pendingEnrollmentTcs = null;
            if (_attached)
            {
                _listener.OnScanReceived -= HandleScanAsync;
                _attached = false;
            }
        }
    }
}
