using ClubOS.Application.Services;
using ClubOS.Infrastructure.Services;

namespace ClubOS.Tests;

public sealed class MobileInfrastructureTests
{
    [Fact]
    public void MobileDeviceTokenStore_CreatesValidatesPersistsAndRevokesTokens()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"clubos-tokens-{Guid.NewGuid():N}.json");
        try
        {
            var store = new MobileDeviceTokenStore(tempFile);
            var staffIssued = store.CreateToken("گوشی پذیرش شیفت عصر", MobileRole.Staff);
            var mgrIssued = store.CreateToken("گوشی مدیر باشگاه", MobileRole.Manager);

            Assert.StartsWith("cmob_", staffIssued.PlaintextToken);
            Assert.Equal(MobileRole.Staff, staffIssued.Summary.Role);
            Assert.Equal(MobileRole.Manager, mgrIssued.Summary.Role);

            // Reload from disk to verify persistence without storing plaintext
            var reloaded = new MobileDeviceTokenStore(tempFile);
            var rawJson = File.ReadAllText(tempFile);
            Assert.DoesNotContain(staffIssued.PlaintextToken, rawJson);

            var validatedStaff = reloaded.ValidateToken(staffIssued.PlaintextToken);
            Assert.NotNull(validatedStaff);
            Assert.Equal(MobileRole.Staff, validatedStaff!.Role);

            // Single-device revocation
            Assert.True(reloaded.RevokeToken(staffIssued.Summary.TokenId));
            Assert.Null(reloaded.ValidateToken(staffIssued.PlaintextToken));
            Assert.NotNull(reloaded.ValidateToken(mgrIssued.PlaintextToken));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task MobileEventBus_FiltersManagerOnlyEventsFromStaffSubscribers()
    {
        var bus = new MobileEventBus();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var staffReceived = new List<MobileLiveEvent>();
        var managerReceived = new List<MobileLiveEvent>();

        var staffTask = Task.Run(async () =>
        {
            await foreach (var e in bus.SubscribeAsync(MobileRole.Staff, cts.Token))
            {
                staffReceived.Add(e);
                if (staffReceived.Count >= 1) break;
            }
        });

        var managerTask = Task.Run(async () =>
        {
            await foreach (var e in bus.SubscribeAsync(MobileRole.Manager, cts.Token))
            {
                managerReceived.Add(e);
                if (managerReceived.Count >= 2) break;
            }
        });

        // Wait briefly for both subscribers to register
        for (var i = 0; i < 20 && bus.ActiveSubscriberCount < 2; i++)
            await Task.Delay(15);

        Assert.Equal(2, bus.ActiveSubscriberCount);

        bus.Publish(new MobileLiveEvent("e1", "daily_close", "بستن صندوق", "گزارش مالی", "reports", null, "manager", DateTime.UtcNow, 3000));
        bus.Publish(new MobileLiveEvent("e2", "locker_opened", "کمد ۱۴", "باز شد", "lockers", 14, "all", DateTime.UtcNow, 3000));

        await Task.WhenAll(staffTask, managerTask);

        Assert.Single(staffReceived);
        Assert.Equal("e2", staffReceived[0].Id);
        Assert.Equal(3000, staffReceived[0].AutoDismissMs);

        Assert.Equal(2, managerReceived.Count);
        Assert.Equal("e1", managerReceived[0].Id);
        Assert.Equal("e2", managerReceived[1].Id);
    }

    [Fact]
    public void MobileAuditLogService_RecordsAndPersistsDailyJsonl()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"clubos-audit-{Guid.NewGuid():N}");
        try
        {
            var audit = new MobileAuditLogService(tempDir);
            var entry = audit.Record("گوشی پرسنل ۱", MobileRole.Staff, "locker_open", 27, "100.64.0.12", "باز شد");

            var recent = audit.GetRecent(10);
            Assert.Single(recent);
            Assert.Equal(27, recent[0].TargetLockerNumber);
            Assert.Equal("staff", recent[0].Role);

            var files = Directory.GetFiles(tempDir, "mobile-audit-*.jsonl");
            Assert.Single(files);
            Assert.Contains("\"TargetLockerNumber\":27", File.ReadAllText(files[0]));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void SlidingWindowRateLimiter_BlocksAfterLimitAndResetsAfterWindow()
    {
        var limiter = new SlidingWindowRateLimiter();
        var window = TimeSpan.FromMilliseconds(80);

        Assert.True(limiter.TryAcquire("dev-1", 2, window));
        Assert.True(limiter.TryAcquire("dev-1", 2, window));
        Assert.False(limiter.TryAcquire("dev-1", 2, window));
        Assert.True(limiter.TryAcquire("dev-2", 2, window));

        Thread.Sleep(100);
        Assert.True(limiter.TryAcquire("dev-1", 2, window));
    }
}
