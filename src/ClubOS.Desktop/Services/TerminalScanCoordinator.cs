using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Interfaces;
using ClubOS.Core.Utilities;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using Microsoft.Extensions.DependencyInjection;

namespace ClubOS.Desktop.Services;

/// <summary>
/// Connects background terminal scans (.101 / .102) to reception check-in/locker logic
/// and pushes live outcome notifications to Reception UI.
/// </summary>
public sealed class TerminalScanCoordinator : IDisposable
{
    private readonly ResilientAccessTerminalListener _listener;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly HardwareRuntimeOptions _hwOptions;
    private readonly LiveCheckInState _liveCheckInState;
    private readonly object _sync = new();
    private bool _attached;

    public AccessScanOutcomeDto? LastOutcome { get; private set; }
    public DateTime? LastOutcomeAtUtc { get; private set; }

    public TerminalScanCoordinator(
        ResilientAccessTerminalListener listener,
        IServiceScopeFactory scopeFactory,
        HardwareRuntimeOptions hwOptions,
        LiveCheckInState liveCheckInState)
    {
        _listener = listener;
        _scopeFactory = scopeFactory;
        _hwOptions = hwOptions;
        _liveCheckInState = liveCheckInState;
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
            SubscriptionEndDate: outcome.SubscriptionEndDate,
            DebtAmountIrr: outcome.DebtAmountIrr,
            AssignedLockerNumber: outcome.Decision.LockerNumber > 0 ? outcome.Decision.LockerNumber : null,
            LockerBoardInfo: null,
            ScannedAtLocal: PersianDateHelper.TehranNow,
            TotalGraceDaysHistory: outcome.TotalGraceDaysHistory,
            StatusHeadline: outcome.StatusHeadline,
            AutoDismissSeconds: 5));

        return outcome;
    }

    private async Task<AccessDecisionResponse> HandleScanAsync(AccessScanEvent scan)
    {
        try
        {
            var outcome = await HandleScanManualOrSimulatedAsync(scan, CancellationToken.None).ConfigureAwait(false);
            return outcome.Decision;
        }
        catch
        {
            return new AccessDecisionResponse(false, 0, 0, 0, 0);
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_attached)
            {
                _listener.OnScanReceived -= HandleScanAsync;
                _attached = false;
            }
        }
    }
}
