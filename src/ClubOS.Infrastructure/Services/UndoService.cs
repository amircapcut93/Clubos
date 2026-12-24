using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Core.Services;
using ClubOS.Core.Utilities;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClubOS.Infrastructure.Services;

public sealed class UndoService
{
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;
    private const int MaxStackSize = 20;
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        WriteIndented = false
    };

    public UndoService(IDbContextFactory<ClubOsDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task<IReadOnlyList<UndoStackItem>> GetUndoStackAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.UndoOperations
            .AsNoTracking()
            .Where(u => !u.IsReverted)
            .OrderByDescending(u => u.CreatedAtUtc)
            .Take(MaxStackSize)
            .Select(u => new UndoStackItem(u.Id, u.ActionType, u.Description, u.EntityType, u.EntityId, u.CreatedAtUtc))
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<UndoStackItem?> PushAsync(
        string actionType,
        string description,
        string entityType,
        int entityId,
        object snapshot,
        CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        // Remove oldest if at capacity
        var count = await db.UndoOperations.CountAsync(u => !u.IsReverted, ct).ConfigureAwait(false);
        if (count >= MaxStackSize)
        {
            var oldest = await db.UndoOperations
                .Where(u => !u.IsReverted)
                .OrderBy(u => u.CreatedAtUtc)
                .FirstOrDefaultAsync(ct).ConfigureAwait(false);
            if (oldest is not null)
            {
                db.UndoOperations.Remove(oldest);
            }
        }

        var op = new UndoOperation
        {
            ActionType = actionType,
            Description = description,
            EntityType = entityType,
            EntityId = entityId,
            SnapshotJson = JsonSerializer.Serialize(snapshot, _jsonOptions),
            CreatedAtUtc = DateTime.UtcNow,
            IsReverted = false
        };

        db.UndoOperations.Add(op);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return new UndoStackItem(op.Id, op.ActionType, op.Description, op.EntityType, op.EntityId, op.CreatedAtUtc);
    }

    public async Task<(bool Success, string? Message, UndoStackItem? UndoneItem)> PopAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        var latest = await db.UndoOperations
            .Where(u => !u.IsReverted)
            .OrderByDescending(u => u.CreatedAtUtc)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);

        if (latest is null)
        {
            return (false, "هیچ عملیات قابل بازگشت وجود ندارد.", null);
        }

        // Mark as reverted
        latest.IsReverted = true;
        db.AuditLogs.Add(new AuditLog { Category = "Undo", Action = latest.ActionType, Details = $"برگرداندن: {latest.Description}" });
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            return (false, $"«{latest.Description}» به ثبت‌های بعدی وابسته است و دیگر قابل برگرداندن نیست.", null);
        }

        var undoneItem = new UndoStackItem(latest.Id, latest.ActionType, latest.Description, latest.EntityType, latest.EntityId, latest.CreatedAtUtc);
        return (true, $"عملیات «{latest.Description}» بازگردانده شد.", undoneItem);
    }

    /// <summary>
    /// Real revert using stored snapshot JSON. Returns (success, message, undoneItem).
    /// </summary>
    public async Task<(bool Success, string? Message, UndoStackItem? UndoneItem)> RevertLastAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        var latest = await db.UndoOperations
            .Where(u => !u.IsReverted)
            .OrderByDescending(u => u.CreatedAtUtc)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);

        if (latest is null)
        {
            return (false, "هیچ عملیات قابل بازگشت وجود ندارد.", null);
        }

        if (!IsRevertible(latest.ActionType))
        {
            return (false, $"عملیات «{latest.ActionType}» ذاتاً برگشت‌ناپذیر است.", null);
        }

        var success = await ApplyRevertAsync(db, latest, ct).ConfigureAwait(false);
        if (!success)
        {
            return (false, $"بازگردانی عملیات «{latest.Description}» انجام نشد (عملیات پشتیبانی نشده).", null);
        }

        latest.IsReverted = true;
        db.AuditLogs.Add(new AuditLog { Category = "Undo", Action = latest.ActionType, Details = $"برگرداندن: {latest.Description}" });
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            return (false, $"«{latest.Description}» به ثبت‌های بعدی وابسته است و دیگر قابل برگرداندن نیست.", null);
        }

        var undoneItem = new UndoStackItem(latest.Id, latest.ActionType, latest.Description, latest.EntityType, latest.EntityId, latest.CreatedAtUtc);
        return (true, $"عملیات «{latest.Description}» با موفقیت بازگردانده شد.", undoneItem);
    }

    private async Task<bool> ApplyRevertAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        try
        {
            return op.ActionType switch
            {
                UndoOperationTypes.MemberCreated => await RevertMemberCreatedAsync(db, op, ct),
                UndoOperationTypes.MemberUpdated => await RevertMemberUpdatedAsync(db, op, ct),
                UndoOperationTypes.MemberDeleted => await RevertMemberDeletedAsync(db, op, ct),
                UndoOperationTypes.SubscriptionAssigned => await RevertSubscriptionAssignedAsync(db, op, ct),
                UndoOperationTypes.SubscriptionRenewed => await RevertSubscriptionRenewedAsync(db, op, ct),
                UndoOperationTypes.DebtSettled => await RevertDebtSettledAsync(db, op, ct),
                UndoOperationTypes.GraceGranted => await RevertGraceGrantedAsync(db, op, ct),
                UndoOperationTypes.GraceSettled => await RevertGraceSettledAsync(db, op, ct),
                UndoOperationTypes.InsuranceUpdated => await RevertInsuranceUpdatedAsync(db, op, ct),
                UndoOperationTypes.FingerprintEnrolled => await RevertFingerprintEnrolledAsync(db, op, ct),
                UndoOperationTypes.FingerprintRemoved => await RevertFingerprintRemovedAsync(db, op, ct),
                UndoOperationTypes.LockerCheckIn => await RevertLockerCheckInAsync(db, op, ct),
                UndoOperationTypes.LockerCheckOut => await RevertLockerCheckOutAsync(db, op, ct),
                UndoOperationTypes.LockerReserved => await RevertLockerReservedAsync(db, op, ct),
                UndoOperationTypes.LockerUnreserved => await RevertLockerUnreservedAsync(db, op, ct),
                UndoOperationTypes.LockerReleased => await RevertLockerReleasedAsync(db, op, ct),
                UndoOperationTypes.LockerEnabled => await RevertLockerEnabledAsync(db, op, ct),
                UndoOperationTypes.LockerDisabled => await RevertLockerDisabledAsync(db, op, ct),
                UndoOperationTypes.BrandUpdated => await RevertBrandUpdatedAsync(db, op, ct),
                _ => false
            };
        }
        catch (DbUpdateException)
        {
            // فقط تداخل دیتابیس؛ خطای برنامه‌نویسی نباید پشت «پشتیبانی نشده» پنهان شود (ریشه undone:false همین بود).
            return false;
        }
    }

    private async Task<bool> RevertMemberCreatedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var member = await db.Members.FindAsync(new object[] { op.EntityId }, ct).ConfigureAwait(false);
        if (member is not null)
        {
            db.Members.Remove(member);
            return true;
        }
        return false;
    }

    private async Task<bool> RevertMemberUpdatedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var member = await db.Members.FindAsync(new object[] { op.EntityId }, ct).ConfigureAwait(false);
        if (member is not null)
        {
            var before = System.Text.Json.JsonSerializer.Deserialize<Member>(op.SnapshotJson);
            if (before is not null)
            {
                member.FirstName = before.FirstName;
                member.LastName = before.LastName;
                member.PhoneNumber = before.PhoneNumber;
                member.NationalCode = before.NationalCode;
                member.BirthDate = before.BirthDate;
                member.Gender = before.Gender;
                member.Status = before.Status;
                member.HasInsurance = before.HasInsurance;
                member.InsuranceStartDate = before.InsuranceStartDate;
                member.FingerprintSlotId = before.FingerprintSlotId;
                member.FingerprintTemplate = before.FingerprintTemplate;
                member.Notes = before.Notes;
                member.CardNumber = before.CardNumber;
                member.PhotoFilePath = before.PhotoFilePath;
                member.UpdatedAtUtc = DateTime.UtcNow;
                return true;
            }
        }
        return false;
    }

    private async Task<bool> RevertMemberDeletedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var before = System.Text.Json.JsonSerializer.Deserialize<Member>(op.SnapshotJson);
        if (before is not null)
        {
            var existing = await db.Members.FindAsync(new object[] { op.EntityId }, ct).ConfigureAwait(false);
            if (existing is null)
            {
                var idTaken = await db.Members.AnyAsync(m => m.Id == op.EntityId, ct).ConfigureAwait(false);
                if (!idTaken)
                {
                    db.Database.ExecuteSqlRaw($"SET IDENTITY_INSERT [dbo].[Members] ON");
                    try
                    {
                        db.Members.Add(before);
                        await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    }
                    finally
                    {
                        db.Database.ExecuteSqlRaw($"SET IDENTITY_INSERT [dbo].[Members] OFF");
                    }
                    return true;
                }
            }
        }
        return false;
    }

    private async Task<bool> RevertSubscriptionAssignedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var sub = await db.MemberSubscriptions.FindAsync(new object[] { op.EntityId }, ct).ConfigureAwait(false);
        if (sub is not null)
        {
            // پرداخت همان اشتراک هم برمی‌گردد، وگرنه درآمد روز بدون اشتراک باقی می‌ماند.
            var payments = await db.PaymentTransactions
                .Where(p => p.SubscriptionId == sub.Id && p.LegacyTransactionId == null)
                .ToListAsync(ct).ConfigureAwait(false);
            db.PaymentTransactions.RemoveRange(payments);
            db.MemberSubscriptions.Remove(sub);
            return true;
        }
        return false;
    }

    private async Task<bool> RevertSubscriptionRenewedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var sub = await db.MemberSubscriptions.FindAsync(new object[] { op.EntityId }, ct).ConfigureAwait(false);
        if (sub is not null)
        {
            var before = System.Text.Json.JsonSerializer.Deserialize<MemberSubscription>(op.SnapshotJson);
            if (before is not null)
            {
                sub.StartDate = before.StartDate;
                sub.EndDate = before.EndDate;
                sub.TotalSessions = before.TotalSessions;
                sub.UsedSessions = before.UsedSessions;
                sub.Status = before.Status;
                sub.TotalAmountIrr = before.TotalAmountIrr;
                sub.PaidAmountIrr = before.PaidAmountIrr;
                sub.DiscountIrr = before.DiscountIrr;
                sub.CoachCommissionAmountIrr = before.CoachCommissionAmountIrr;
                sub.PlanId = before.PlanId;
                sub.CoachId = before.CoachId;
                return true;
            }
        }
        return false;
    }

    private async Task<bool> RevertDebtSettledAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(op.SnapshotJson);
        if (!doc.RootElement.TryGetProperty("PaymentId", out var paymentId) ||
            !doc.RootElement.TryGetProperty("Allocations", out var allocations))
        {
            return false; // رکورد قدیمی: معلوم نیست پول روی کدام اشتراک نشسته؛ حدس زدن سند مالی ممنوع.
        }

        var payment = await db.PaymentTransactions.FindAsync(new object[] { paymentId.GetInt64() }, ct).ConfigureAwait(false);
        if (payment is null) return false;

        foreach (var item in allocations.EnumerateArray())
        {
            var sub = await db.MemberSubscriptions.FindAsync(new object[] { item.GetProperty("SubscriptionId").GetInt32() }, ct).ConfigureAwait(false);
            if (sub is null) return false;
            sub.PaidAmountIrr = Math.Max(0, sub.PaidAmountIrr - item.GetProperty("AmountIrr").GetInt64());
        }

        db.PaymentTransactions.Remove(payment);
        return true;
    }

    private async Task<bool> RevertGraceGrantedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var grace = await db.GraceExtensionRecords.FindAsync(new object[] { (long)op.EntityId }, ct).ConfigureAwait(false);
        if (grace is not null)
        {
            if (!grace.IsSettled)
            {
                var sub = grace.SubscriptionId.HasValue
                    ? await db.MemberSubscriptions.FindAsync(new object[] { grace.SubscriptionId.Value }, ct).ConfigureAwait(false)
                    : null;
                if (sub is not null)
                {
                    sub.EndDate = grace.PreviousEndDate;
                    sub.TotalSessions = Math.Max(sub.UsedSessions, sub.TotalSessions - grace.SessionsAdded);
                    if (sub.EndDate.Date < PersianDateHelper.TehranToday) sub.Status = SubscriptionStatus.Expired;
                    else if (sub.RemainingSessions <= 0) sub.Status = SubscriptionStatus.Completed;
                }
                db.GraceExtensionRecords.Remove(grace);
            }
            else
            {
                grace.IsSettled = false;
                grace.SettledAtUtc = null;
            }
            return true;
        }
        return false;
    }

    private async Task<bool> RevertGraceSettledAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var grace = await db.GraceExtensionRecords.FindAsync(new object[] { (long)op.EntityId }, ct).ConfigureAwait(false);
        if (grace is not null && grace.IsSettled)
        {
            grace.IsSettled = false;
            grace.SettledAtUtc = null;
            return true;
        }
        return false;
    }

    private async Task<bool> RevertInsuranceUpdatedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var member = await db.Members.FindAsync(new object[] { op.EntityId }, ct).ConfigureAwait(false);
        if (member is not null)
        {
            var before = System.Text.Json.JsonSerializer.Deserialize<Member>(op.SnapshotJson);
            if (before is not null)
            {
                member.HasInsurance = before.HasInsurance;
                member.InsuranceStartDate = before.InsuranceStartDate;
                member.UpdatedAtUtc = DateTime.UtcNow;
                return true;
            }
        }
        return false;
    }

    private async Task<bool> RevertFingerprintEnrolledAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var fp = await db.MemberFingerprints.FindAsync(new object[] { op.EntityId }, ct).ConfigureAwait(false);
        if (fp is not null)
        {
            db.MemberFingerprints.Remove(fp);
            return true;
        }
        return false;
    }

    private async Task<bool> RevertFingerprintRemovedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var before = System.Text.Json.JsonSerializer.Deserialize<MemberFingerprint>(op.SnapshotJson);
        if (before is not null)
        {
            var existing = await db.MemberFingerprints
                .FirstOrDefaultAsync(f => f.MemberId == before.MemberId && f.SlotIndex == before.SlotIndex, ct).ConfigureAwait(false);
            if (existing is null)
            {
                db.MemberFingerprints.Add(before);
                return true;
            }
        }
        return false;
    }

    private async Task<bool> RevertLockerCheckInAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var attendance = await db.AttendanceRecords.FindAsync(new object[] { (long)op.EntityId }, ct).ConfigureAwait(false);
        if (attendance is not null)
        {
            // جلسه کسرشده برمی‌گردد و تردد از آمار روز بیرون می‌رود (ردش در AuditLogs می‌ماند).
            var consumed = true;
            using (var doc = JsonDocument.Parse(op.SnapshotJson))
            {
                if (doc.RootElement.TryGetProperty("SessionConsumed", out var flag)) consumed = flag.GetBoolean();
            }
            if (consumed && attendance.SubscriptionId.HasValue)
            {
                var sub = await db.MemberSubscriptions.FindAsync(new object[] { attendance.SubscriptionId.Value }, ct).ConfigureAwait(false);
                if (sub is not null && sub.UsedSessions > 0) sub.UsedSessions--;
            }

            attendance.ExitedAtUtc = DateTime.UtcNow;
            attendance.IsBlocked = true;
            attendance.BlockReason = "برگردانده‌شده از پذیرش";
            attendance.SubscriptionId = null;

            var assignment = await db.LockerAssignments
                .FirstOrDefaultAsync(a => a.AttendanceId == attendance.Id && a.IsActive, ct).ConfigureAwait(false);
            if (assignment is not null) db.LockerAssignments.Remove(assignment);
            return true;
        }
        return false;
    }

    private async Task<bool> RevertLockerCheckOutAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var attendance = await db.AttendanceRecords.FindAsync(new object[] { (long)op.EntityId }, ct).ConfigureAwait(false);
        if (attendance is not null)
        {
            attendance.ExitedAtUtc = null;
            // Re-create locker assignment
            if (attendance.LockerNumber.HasValue)
            {
                var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == attendance.LockerNumber.Value, ct).ConfigureAwait(false);
                if (locker is not null)
                {
                    // Check if already has active assignment
                    var existing = await db.LockerAssignments
                        .FirstOrDefaultAsync(a => a.LockerId == locker.Id && a.IsActive, ct).ConfigureAwait(false);
                    if (existing is not null) return false; // کمد به نفر دیگری داده شده؛ «موفق» گزارش نده.
                    db.LockerAssignments.Add(new LockerAssignment
                    {
                        LockerId = locker.Id,
                        MemberId = attendance.MemberId,
                        AttendanceId = attendance.Id,
                        AssignedAtUtc = attendance.EnteredAtUtc,
                        IsActive = true
                    });
                }
            }
            return true;
        }
        return false;
    }

    private async Task<bool> RevertLockerReservedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == op.EntityId, ct).ConfigureAwait(false);
        if (locker is not null)
        {
            locker.ReservedForMemberId = null;
            return true;
        }
        return false;
    }

    private async Task<bool> RevertLockerUnreservedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var before = System.Text.Json.JsonSerializer.Deserialize<Locker>(op.SnapshotJson);
        if (before is not null)
        {
            var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == before.LockerNumber, ct).ConfigureAwait(false);
            if (locker is not null)
            {
                locker.ReservedForMemberId = before.ReservedForMemberId;
                return true;
            }
        }
        return false;
    }

    private async Task<bool> RevertLockerReleasedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var attendance = await db.AttendanceRecords.FindAsync(new object[] { (long)op.EntityId }, ct).ConfigureAwait(false);
        if (attendance is not null && attendance.ExitedAtUtc.HasValue)
        {
            attendance.ExitedAtUtc = null;
            if (attendance.LockerNumber.HasValue)
            {
                var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == attendance.LockerNumber.Value, ct).ConfigureAwait(false);
                if (locker is not null)
                {
                    var existing = await db.LockerAssignments
                        .FirstOrDefaultAsync(a => a.LockerId == locker.Id && a.IsActive, ct).ConfigureAwait(false);
                    if (existing is not null) return false; // کمد به نفر دیگری داده شده؛ «موفق» گزارش نده.
                    db.LockerAssignments.Add(new LockerAssignment
                    {
                        LockerId = locker.Id,
                        MemberId = attendance.MemberId,
                        AttendanceId = attendance.Id,
                        AssignedAtUtc = attendance.EnteredAtUtc,
                        IsActive = true
                    });
                }
            }
            return true;
        }
        return false;
    }

    private async Task<bool> RevertLockerEnabledAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == op.EntityId, ct).ConfigureAwait(false);
        if (locker is not null)
        {
            locker.IsEnabled = false;
            return true;
        }
        return false;
    }

    private async Task<bool> RevertLockerDisabledAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == op.EntityId, ct).ConfigureAwait(false);
        if (locker is not null)
        {
            locker.IsEnabled = true;
            return true;
        }
        return false;
    }

    private async Task<bool> RevertBrandUpdatedAsync(ClubOsDbContext db, UndoOperation op, CancellationToken ct)
    {
        var brand = await db.BrandProfiles.FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (brand is not null)
        {
            var before = System.Text.Json.JsonSerializer.Deserialize<BrandProfile>(op.SnapshotJson);
            if (before is not null)
            {
                brand.ClubName = before.ClubName;
                brand.Subtitle = before.Subtitle;
                brand.PrimaryAccentHex = before.PrimaryAccentHex;
                brand.SecondaryAccentHex = before.SecondaryAccentHex;
                brand.IsDarkModeDefault = before.IsDarkModeDefault;
                brand.LogoFilePath = before.LogoFilePath;
                brand.ActiveSkinKey = before.ActiveSkinKey;
                brand.ReceiptFooterText = before.ReceiptFooterText;
                brand.DefaultLockerOpenSeconds = before.DefaultLockerOpenSeconds;
                brand.OverdueLockerAlertHours = before.OverdueLockerAlertHours;
                brand.DoubleScanCooldownSeconds = before.DoubleScanCooldownSeconds;
                brand.UpdatedAtUtc = DateTime.UtcNow;
                return true;
            }
        }
        return false;
    }

    private static bool IsRevertible(string actionType)
    {
        var nonRevertible = new[]
        {
            UndoOperationTypes.HardwarePulse,
            UndoOperationTypes.HardwareBuzzer,
            UndoOperationTypes.LockerOpenPhysical,
            UndoOperationTypes.BiometricScan,
            UndoOperationTypes.ExternalApiCall,
            UndoOperationTypes.PrintReceipt,
            UndoOperationTypes.EmailSent,
            UndoOperationTypes.SmsSent
        };

        return !nonRevertible.Contains(actionType);
    }
}

// Removed duplicate UndoOperationTypes - use ClubOS.Core.Services.UndoOperationTypes instead