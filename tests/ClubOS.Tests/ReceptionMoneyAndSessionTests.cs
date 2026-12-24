using ClubOS.Application.DTOs;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Infrastructure.Persistence;
using ClubOS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Tests;

public sealed class ReceptionMoneyAndSessionTests
{
    private sealed class Factory(DbContextOptions<ClubOsDbContext> options) : IDbContextFactory<ClubOsDbContext>
    {
        public ClubOsDbContext CreateDbContext() => new(options);
    }

    private sealed class FakeLocker : ILockerController
    {
        public Task<LockerCommandResult> OpenLockerAsync(int lockerNumber, string boardIp, int boardPortZeroBased, int openDurationMs = 30000, CancellationToken cancellationToken = default) =>
            Task.FromResult(new LockerCommandResult(true, lockerNumber, boardIp, boardPortZeroBased, 1, 1, false, null, "Acked"));
        public Task<BoardHealthSnapshot> CheckBoardHealthAsync(string boardIp, int tcpPort = 80, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BoardHealthSnapshot(boardIp, true, 1, 0, 0, DateTime.UtcNow));
    }

    private static async Task<(ReceptionService Svc, IDbContextFactory<ClubOsDbContext> Db, int MemberId, MembershipPlan Plan)> SetupAsync()
    {
        var factory = new Factory(new DbContextOptionsBuilder<ClubOsDbContext>().UseInMemoryDatabase($"money_{Guid.NewGuid():N}").Options);
        await DatabaseInitializer.EnsureInitializedAsync(factory);
        var svc = new ReceptionService(factory, new FakeLocker(), new UndoService(factory));
        var member = await svc.CreateMemberAsync(new CreateMemberRequest("آرش", "نمونه", "09121112233", null, null, Gender.Male, null, [], false, null));
        return (svc, factory, member.Id, (await svc.GetMembershipPlansAsync())[0]);
    }

    private static AssignSubscriptionRequest Pay(int memberId, MembershipPlan plan, long paidIrr) =>
        new(memberId, plan.Id, paidIrr, 0, PaymentMethod.Cash);

    [Fact]
    public async Task Undo_CheckIn_ReturnsSession_FreesLocker_AndLeavesDailyStats()
    {
        var (svc, dbf, memberId, plan) = await SetupAsync();
        await svc.AssignSubscriptionAsync(Pay(memberId, plan, plan.PriceIrr));
        await svc.CheckInMemberToLockerAsync(5, memberId);

        var undo = await svc.UndoLastAsync();

        Assert.True(undo.Success, undo.Message);
        await using var db = dbf.CreateDbContext();
        Assert.Equal(0, (await db.MemberSubscriptions.SingleAsync()).UsedSessions);
        Assert.False(await db.LockerAssignments.AnyAsync());
        Assert.Equal(0, (await svc.GetDashboardSummaryAsync()).TodayEntriesCount);
    }

    [Fact]
    public async Task Undo_DebtSettlement_RestoresDebt_AndRemovesOnlyThatPayment()
    {
        var (svc, dbf, memberId, plan) = await SetupAsync();
        await svc.AssignSubscriptionAsync(Pay(memberId, plan, plan.PriceIrr - 1_000_000));
        await svc.SettleMemberDebtAsync(new SettleDebtRequest(memberId, 1_000_000, PaymentMethod.CardPos));

        var undo = await svc.UndoLastAsync();

        Assert.True(undo.Success, undo.Message);
        await using var db = dbf.CreateDbContext();
        Assert.Equal(1_000_000, (await db.MemberSubscriptions.SingleAsync()).DebtAmountIrr);
        var left = await db.PaymentTransactions.SingleAsync();
        Assert.Equal(PaymentCategory.MembershipFee, left.Category);
        Assert.Equal(plan.PriceIrr - 1_000_000, left.AmountIrr);
    }

    [Fact]
    public async Task Undo_Grace_RestoresPreviousEndDateAndSessions()
    {
        var (svc, dbf, memberId, plan) = await SetupAsync();
        var sub = await svc.AssignSubscriptionAsync(Pay(memberId, plan, plan.PriceIrr));
        await svc.GrantGraceExtensionAsync(new GrantGraceExtensionRequest(memberId, 2, 1, "آزمون"));

        Assert.True((await svc.UndoLastAsync()).Success);
        await using var db = dbf.CreateDbContext();
        var after = await db.MemberSubscriptions.SingleAsync();
        Assert.Equal(sub.EndDate.Date, after.EndDate.Date);
        Assert.Equal(plan.TotalSessions, after.TotalSessions);
    }

    [Fact]
    public async Task EarlyRenewal_StartsAfterPreviousEnd_ConsumesOldSessionsFirst_AndLinksPayment()
    {
        var (svc, dbf, memberId, plan) = await SetupAsync();
        var first = await svc.AssignSubscriptionAsync(Pay(memberId, plan, plan.PriceIrr));
        var second = await svc.AssignSubscriptionAsync(Pay(memberId, plan, plan.PriceIrr));
        Assert.Equal(first.EndDate.Date.AddDays(1), second.StartDate.Date);

        await svc.CheckInMemberToLockerAsync(5, memberId);
        await using var db = dbf.CreateDbContext();
        Assert.Equal(1, (await db.MemberSubscriptions.SingleAsync(s => s.Id == first.Id)).UsedSessions);
        Assert.Equal(0, (await db.MemberSubscriptions.SingleAsync(s => s.Id == second.Id)).UsedSessions);
        Assert.Equal(new int?[] { first.Id, second.Id }, await db.PaymentTransactions.OrderBy(p => p.Id).Select(p => p.SubscriptionId).ToArrayAsync());
    }

    [Fact]
    public async Task RefundedMember_IsRejected_ByEntryTerminal()
    {
        var (svc, dbf, memberId, plan) = await SetupAsync();
        var sub = await svc.AssignSubscriptionAsync(Pay(memberId, plan, plan.PriceIrr));
        await svc.EnrollMemberFingerprintAsync(memberId, new FingerprintEnrollmentInput(1, "شست راست", 777, null));
        await new FinanceSplitService(dbf).RefundSubscriptionAsync(new RefundSubscriptionRequest("t-refund", sub.Id, 1000, PaymentMethod.Cash, "آزمون", true, "Test"));

        var scan = await svc.ProcessAccessScanAsync(new AccessScanEvent("ترمینال ورودی (.101)", 43101, null, 777, DateTime.UtcNow));
        Assert.False(scan.Decision.Allowed);
    }

    [Fact]
    public async Task Assign_HonoursSessionsAndExtraDays_AndRejectsDuplicateFormKey()
    {
        var (svc, dbf, memberId, plan) = await SetupAsync();
        var request = Pay(memberId, plan, plan.PriceIrr) with { SessionsOverride = 20, ExtraDays = 7, IdempotencyKey = "aw-form-0001" };
        var sub = await svc.AssignSubscriptionAsync(request);

        Assert.Equal(20, sub.TotalSessions);
        Assert.Equal(plan.DurationDays + 7, (sub.EndDate.Date - sub.StartDate.Date).Days);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.AssignSubscriptionAsync(request));
        await using var db = dbf.CreateDbContext();
        Assert.Equal(1, await db.PaymentTransactions.CountAsync());
    }
}
