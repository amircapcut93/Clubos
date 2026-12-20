namespace ClubOS.Desktop;

public sealed record LiveCheckInSheetModel(
    bool IsAllowed,
    bool IsGraceActive,
    int? MemberId,
    string MemberCode,
    string FullName,
    string PhoneNumber,
    int FingerprintSlotId,
    string TerminalName,
    string PlanTitle,
    int RemainingSessions,
    int TotalSessions,
    DateTime SubscriptionStartDate,
    DateTime SubscriptionEndDate,
    long DebtAmountIrr,
    int? AssignedLockerNumber,
    string? LockerBoardInfo,
    DateTime ScannedAtLocal,
    int TotalGraceDaysHistory,
    string StatusHeadline,
    int AutoDismissSeconds = 5);

public sealed class LiveCheckInState
{
    public LiveCheckInSheetModel? CurrentSheet { get; private set; }
    public event Action? OnChanged;

    public void Show(LiveCheckInSheetModel model)
    {
        CurrentSheet = model;
        OnChanged?.Invoke();
    }

    public void Dismiss()
    {
        CurrentSheet = null;
        OnChanged?.Invoke();
    }

    public static LiveCheckInSheetModel CreateSampleAllowed() => new(
        IsAllowed: true,
        IsGraceActive: false,
        MemberId: null,
        MemberCode: "M-01042",
        FullName: "امیرحسین کریمی",
        PhoneNumber: "0912-345-6789",
        FingerprintSlotId: 42,
        TerminalName: "ورودی",
        PlanTitle: "ماهانه ۱۶ جلسه",
        RemainingSessions: 11,
        TotalSessions: 16,
        SubscriptionStartDate: ClubOS.Core.Utilities.PersianDateHelper.TehranToday.AddDays(-30),
        SubscriptionEndDate: ClubOS.Core.Utilities.PersianDateHelper.TehranToday.AddDays(18),
        DebtAmountIrr: 0,
        AssignedLockerNumber: 15,
        LockerBoardInfo: null,
        ScannedAtLocal: ClubOS.Core.Utilities.PersianDateHelper.TehranNow,
        TotalGraceDaysHistory: 0,
        StatusHeadline: "ورود مجاز • کمد ۱۵ باز شد",
        AutoDismissSeconds: 5);

    public static LiveCheckInSheetModel CreateSampleExpired() => new(
        IsAllowed: false,
        IsGraceActive: false,
        MemberId: null,
        MemberCode: "M-01108",
        FullName: "سعید رضایی",
        PhoneNumber: "0935-220-4411",
        FingerprintSlotId: 108,
        TerminalName: "ورودی",
        PlanTitle: "ماهانه ۱۲ جلسه",
        RemainingSessions: 0,
        TotalSessions: 12,
        SubscriptionStartDate: ClubOS.Core.Utilities.PersianDateHelper.TehranToday.AddDays(-45),
        SubscriptionEndDate: ClubOS.Core.Utilities.PersianDateHelper.TehranToday.AddDays(-2),
        DebtAmountIrr: 2_500_000,
        AssignedLockerNumber: null,
        LockerBoardInfo: null,
        ScannedAtLocal: ClubOS.Core.Utilities.PersianDateHelper.TehranNow,
        TotalGraceDaysHistory: 1,
        StatusHeadline: "شهریه تمام شده است",
        AutoDismissSeconds: 5);
}
