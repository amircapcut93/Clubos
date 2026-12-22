using System.Text.Json;
using System.Text.RegularExpressions;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Tests;

public sealed class AlphaWallContractTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ClubOS.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate ClubOS.sln root from test base directory.");
    }

    [Fact]
    public void UiPack_Manifest_HasExact84LockerTopology_AndActiveMatchesPack()
    {
        var root = FindRepoRoot();
        var packPath = Path.Combine(root, "ui-packs", "clubos-ui-alpha-locker-wall.html");
        var activePath = Path.Combine(root, "ui-packs", "active.html");

        Assert.True(File.Exists(packPath), $"Missing {packPath}");
        Assert.True(File.Exists(activePath), $"Missing {activePath}");

        var packBytes = File.ReadAllBytes(packPath);
        var activeBytes = File.ReadAllBytes(activePath);
        Assert.Equal(packBytes, activeBytes);

        var html = File.ReadAllText(packPath);
        var m = Regex.Match(html, @"id=""clubos-ui-manifest"">\s*(\{.*?\})\s*</script>", RegexOptions.Singleline);
        Assert.True(m.Success, "Could not locate #clubos-ui-manifest JSON block.");

        using var doc = JsonDocument.Parse(m.Groups[1].Value);
        var api = doc.RootElement.GetProperty("api");
        var layout = api.GetProperty("boardLayout").EnumerateArray().Select(e => e.GetInt32()).ToArray();
        Assert.Equal(new[] { 16, 16, 12, 16, 16, 8 }, layout);
        Assert.Equal(84, layout.Sum());

        var ops = api.GetProperty("ops");
        foreach (var required in new[] { "locker.open", "locker.off", "locker.on", "visit.in", "visit.out", "member.add", "member.renew", "hw.scan" })
        {
            Assert.True(ops.TryGetProperty(required, out _), $"Manifest missing required op '{required}'.");
        }
    }

    [Fact]
    public async Task LockerNotes_PersistAcrossDbContexts_InMemory()
    {
        var dbName = $"ClubOS_LockerNotes_{Guid.NewGuid():N}";
        var opts = new DbContextOptionsBuilder<ClubOsDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        await using (var db1 = new ClubOsDbContext(opts))
        {
            db1.LockerBoards.Add(new LockerBoard { Id = 1, Name = "برد ۱", IpAddress = "192.168.1.201", Capacity = 16 });
            db1.Lockers.Add(new Locker { Id = 5, LockerNumber = 5, BoardId = 1, BoardPortZeroBased = 4, IsEnabled = false, Notes = "لولای در خراب است" });
            await db1.SaveChangesAsync();
        }

        await using (var db2 = new ClubOsDbContext(opts))
        {
            var notes = await db2.Lockers.AsNoTracking()
                .Where(l => l.Notes != null && l.Notes != "")
                .ToDictionaryAsync(l => l.LockerNumber, l => l.Notes!);
            Assert.Single(notes);
            Assert.Equal("لولای در خراب است", notes[5]);
        }

        await using (var db3 = new ClubOsDbContext(opts))
        {
            var locker = await db3.Lockers.FirstAsync(l => l.LockerNumber == 5);
            locker.IsEnabled = true;
            locker.Notes = null;
            await db3.SaveChangesAsync();
        }

        await using (var db4 = new ClubOsDbContext(opts))
        {
            var cleared = await db4.Lockers.AsNoTracking().FirstAsync(l => l.LockerNumber == 5);
            Assert.True(cleared.IsEnabled);
            Assert.Null(cleared.Notes);
        }
    }

    [Fact]
    public async Task SnapshotEntities_PaymentsRefundsAndVisits_QueryCleanly()
    {
        var dbName = $"ClubOS_SnapshotEntities_{Guid.NewGuid():N}";
        var opts = new DbContextOptionsBuilder<ClubOsDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        await using var db = new ClubOsDbContext(opts);
        var member = new Member { MemberCode = "M-1001", FirstName = "آلفا", LastName = "تست", PhoneNumber = "09120001122" };
        var plan = new MembershipPlan { Title = "بدنسازی", DurationDays = 30, TotalSessions = 12, PriceIrr = 15_000_000, WeeklyLimit = 3, IsActive = true };
        var board = new LockerBoard { Name = "برد ۱", IpAddress = "192.168.1.201", Capacity = 16 };
        db.Members.Add(member);
        db.MembershipPlans.Add(plan);
        db.LockerBoards.Add(board);
        await db.SaveChangesAsync();

        var locker = new Locker { LockerNumber = 3, BoardId = board.Id, BoardPortZeroBased = 2, IsEnabled = true };
        var sub = new MemberSubscription
        {
            MemberId = member.Id,
            PlanId = plan.Id,
            StartDate = DateTime.UtcNow.Date,
            EndDate = DateTime.UtcNow.Date.AddDays(30),
            TotalSessions = 12,
            TotalAmountIrr = 15_000_000,
            PaidAmountIrr = 15_000_000
        };
        db.Lockers.Add(locker);
        db.MemberSubscriptions.Add(sub);
        await db.SaveChangesAsync();

        db.LockerAssignments.Add(new LockerAssignment { LockerId = locker.Id, MemberId = member.Id, AssignedAtUtc = DateTime.UtcNow, IsActive = true });
        db.PaymentTransactions.Add(new PaymentTransaction { MemberId = member.Id, SubscriptionId = sub.Id, AmountIrr = 15_000_000, Method = PaymentMethod.CardPos, Category = PaymentCategory.MembershipFee, PaidAtUtc = DateTime.UtcNow });
        db.RefundRecords.Add(new RefundRecord { IdempotencyKey = "ref-1", MemberId = member.Id, SubscriptionId = sub.Id, RefundAmountIrr = 5_000_000, Reason = "انصراف عضو", RefundedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var todayStartUtc = DateTime.UtcNow.Date.AddHours(-4);
        var visits = await db.LockerAssignments.Include(a => a.Locker)
            .Where(a => a.Locker != null && (a.IsActive || a.AssignedAtUtc >= todayStartUtc))
            .AsNoTracking().ToListAsync();
        var payments = await db.PaymentTransactions.AsNoTracking()
            .Where(p => p.PaidAtUtc >= DateTime.UtcNow.AddDays(-90)).ToListAsync();
        var refunds = await db.RefundRecords.AsNoTracking().ToListAsync();
        var multiPlans = await db.MembershipPlans.Include(p => p.PlanDisciplines).ThenInclude(pd => pd.Discipline)
            .AsNoTracking().Where(p => p.IsActive && p.WeeklyLimit.HasValue && p.WeeklyLimit > 0).ToListAsync();

        Assert.Single(visits);
        Assert.Single(payments);
        Assert.Single(refunds);
        Assert.Single(multiPlans);
    }
}
