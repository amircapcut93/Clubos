namespace ClubOS.Application.Services;

public enum MobileRole
{
    Staff = 0,
    Manager = 1
}

public sealed record MobileDeviceTokenSummary(
    string TokenId,
    string DeviceLabel,
    MobileRole Role,
    DateTime CreatedAtUtc,
    DateTime? LastSeenAtUtc,
    bool IsRevoked);

public sealed record IssuedMobileTokenResult(
    MobileDeviceTokenSummary Summary,
    string PlaintextToken);

public sealed record MobileAuditEntry(
    string Id,
    DateTime TimestampUtc,
    string TimestampTehran,
    string DeviceLabel,
    string Role,
    string Action,
    int? TargetLockerNumber,
    string ClientIp,
    string Details);

public sealed record MobileLiveEvent(
    string Id,
    string Type,
    string Title,
    string Message,
    string RouteHint,
    int? TargetId,
    string Audience, // "all" | "manager"
    DateTime CreatedAtUtc,
    int AutoDismissMs = 3000);

public interface IMobileDeviceTokenStore
{
    IssuedMobileTokenResult CreateToken(string deviceLabel, MobileRole role);
    MobileDeviceTokenSummary? ValidateToken(string? rawToken);
    IReadOnlyList<MobileDeviceTokenSummary> ListTokens();
    bool RevokeToken(string tokenId);
}

public interface IMobileAuditLogService
{
    MobileAuditEntry Record(
        string deviceLabel,
        MobileRole role,
        string action,
        int? targetLockerNumber,
        string clientIp,
        string details);

    IReadOnlyList<MobileAuditEntry> GetRecent(int limit = 100);
}

public interface IMobileEventBus
{
    int ActiveSubscriberCount { get; }
    void Publish(MobileLiveEvent liveEvent);
    IAsyncEnumerable<MobileLiveEvent> SubscribeAsync(MobileRole role, CancellationToken ct);
}

public interface ISlidingWindowRateLimiter
{
    bool TryAcquire(string key, int maxRequests, TimeSpan window);
}
