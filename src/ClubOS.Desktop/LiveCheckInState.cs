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
    DateTime SubscriptionEndDate,
    long DebtAmountIrr,
    int? AssignedLockerNumber,
    string? LockerBoardInfo,
    DateTime ScannedAtLocal,
    int TotalGraceDaysHistory,
    string StatusHeadline,
    string StatusSubtext,
    bool IsSimulatedPreview = false);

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
        FullName: "امیرحسین کریمی (نمونه شبیه‌سازی)",
        PhoneNumber: "0912-345-6789",
        FingerprintSlotId: 42,
        TerminalName: "ترمینال ورودی و گیت (.101)",
        PlanTitle: "ماهانه ۱۶ جلسه بدنسازی",
        RemainingSessions: 11,
        TotalSessions: 16,
        SubscriptionEndDate: DateTime.Today.AddDays(18),
        DebtAmountIrr: 0,
        AssignedLockerNumber: 15,
        LockerBoardInfo: "برد ۱ (.201) • پورت ۱۵",
        ScannedAtLocal: DateTime.Now,
        TotalGraceDaysHistory: 0,
        StatusHeadline: "ورود مجاز — گیت و کمد شماره ۱۵ باز شد",
        StatusSubtext: "احراز هویت اثرانگشت با موفقیت انجام شد و ۱ جلسه از اشتراک کسر گردید.",
        IsSimulatedPreview: true);

    public static LiveCheckInSheetModel CreateSampleExpired() => new(
        IsAllowed: false,
        IsGraceActive: false,
        MemberId: null,
        MemberCode: "M-01108",
        FullName: "سعید رضایی (نمونه شبیه‌سازی)",
        PhoneNumber: "0935-220-4411",
        FingerprintSlotId: 108,
        TerminalName: "ترمینال ورودی و گیت (.101)",
        PlanTitle: "ماهانه ۱۲ جلسه بدنسازی",
        RemainingSessions: 0,
        TotalSessions: 12,
        SubscriptionEndDate: DateTime.Today.AddDays(-2),
        DebtAmountIrr: 2_500_000,
        AssignedLockerNumber: null,
        LockerBoardInfo: null,
        ScannedAtLocal: DateTime.Now,
        TotalGraceDaysHistory: 1,
        StatusHeadline: "ورود متوقف شد — شهریه عضو به پایان رسیده است",
        StatusSubtext: "در صورت موافقت پذیرش، می‌توانید با یک کلیک ۱ یا ۲ روز مهلت موقت در پرونده ثبت کرده و ورود را باز کنید.",
        IsSimulatedPreview: true);
}
