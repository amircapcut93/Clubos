using ClubOS.Application.DTOs;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;

namespace ClubOS.Application.Services;

public interface ISubscriptionUpgradeService
{
    Task<IReadOnlyList<Discipline>> GetDisciplinesAsync(CancellationToken ct = default);
    Task<Discipline> CreateDisciplineAsync(string code, string name, CancellationToken ct = default);
    Task<IReadOnlyList<SessionSchedule>> GetSchedulesAsync(CancellationToken ct = default);
    Task<SessionSchedule> CreateScheduleAsync(SessionScheduleInput input, CancellationToken ct = default);
    Task<IReadOnlyList<MembershipPlan>> GetPlansWithDisciplinesAsync(CancellationToken ct = default);
    Task<MembershipPlan> CreateMultiSportPlanAsync(CreateMultiSportPlanRequest request, CancellationToken ct = default);
    Task<MemberSubscription> EnrollMemberAsync(EnrollSubscriptionRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<MemberSubscription>> GetMemberSubscriptionsAsync(int memberId, CancellationToken ct = default);
    Task<SubscriptionCheckInResult> CheckInWithRulesAsync(int memberId, int? disciplineId = null, int? lockerNumber = null, CancellationToken ct = default);
}

public interface IFinanceSplitService
{
    Task<SplitPaymentResult> RecordSplitPaymentAsync(RecordSplitPaymentRequest request, CancellationToken ct = default);
    Task<RefundResult> RefundSubscriptionAsync(RefundSubscriptionRequest request, CancellationToken ct = default);
    Task<DailyCloseReportDto> GetDailyCloseReportAsync(DateTime? targetDateUtc = null, CancellationToken ct = default);
    Task<IReadOnlyList<IncomeCenter>> GetIncomeCentersAsync(CancellationToken ct = default);
    Task<IReadOnlyList<CostCenter>> GetCostCentersAsync(CancellationToken ct = default);
}

public interface IHardwareBridgeAndBiometricsService
{
    bool ValidateBridgeToken(string? providedToken);
    string GetBridgeTokenHint();
    Task<IReadOnlyList<HardwareDevice>> GetDevicesAsync(CancellationToken ct = default);
    Task<DeviceEvent> RecordHeartbeatAsync(BridgeHeartbeatRequest request, CancellationToken ct = default);
    Task<BridgeCommandSnapshot> EnqueueDeviceCommandAsync(BridgeCommandRequest request, CancellationToken ct = default);
    IReadOnlyList<BridgeCommandSnapshot> DrainPendingCommandsForBridge(int? deviceId = null);
    Task<BridgeCommandSnapshot?> AcknowledgeCommandAsync(string commandId, bool succeeded, string? message = null, CancellationToken ct = default);
    Task<LockerCommandResult> OpenLockerWithAuditAsync(int lockerNumber, string actor = "Reception", CancellationToken ct = default);
    Task<IReadOnlyList<LockerZone>> GetLockerZonesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<LockerEvent>> GetRecentLockerEventsAsync(int limit = 50, CancellationToken ct = default);
    Task<MemberCredential> AddMemberCredentialAsync(CreateCredentialRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<MemberCredential>> GetMemberCredentialsAsync(int memberId, CancellationToken ct = default);
    Task<DeviceSyncJob> EnqueueSyncJobAsync(CreateDeviceSyncJobRequest request, CancellationToken ct = default);
    Task<DeviceSyncJob?> UpdateSyncJobStatusAsync(long jobId, DeviceSyncStatus status, string? resultMessage = null, CancellationToken ct = default);
    Task<IReadOnlyList<DeviceSyncJob>> GetSyncJobsAsync(int? deviceId = null, int limit = 50, CancellationToken ct = default);
    Task<BridgeCommandSnapshot> SendLcdRemainingSessionsAsync(LcdDisplayCommandRequest request, CancellationToken ct = default);
}
