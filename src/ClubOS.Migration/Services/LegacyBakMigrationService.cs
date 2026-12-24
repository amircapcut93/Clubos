using System.Globalization;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Core.Utilities;
using ClubOS.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Migration.Services;

/// <summary>
/// Isolated legacy .bak inspector and clean-room Borna migration orchestrator.
/// Only targets the configured isolated SQL Server instance (MSSQL$BORNA_TEST)
/// and refuses to operate against production database names ("club").
/// </summary>
public sealed class LegacyBakMigrationService : ILegacyBakMigrator
{
    private readonly string _isolatedMasterConnectionString;
    private readonly IDbContextFactory<ClubOsDbContext>? _targetDbFactory;

    public LegacyBakMigrationService(
        string isolatedMasterConnectionString,
        IDbContextFactory<ClubOsDbContext>? targetDbFactory = null)
    {
        _isolatedMasterConnectionString = isolatedMasterConnectionString;
        _targetDbFactory = targetDbFactory;
    }

    public async Task<LegacyBackupInspection> InspectBackupAsync(
        string backupFilePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(backupFilePath) || !File.Exists(backupFilePath))
        {
            return new LegacyBackupInspection(backupFilePath, false, null, null, 0, "فایل پشتیبان (.bak) در مسیر داده‌شده پیدا نشد.");
        }

        try
        {
            await EnsureIsolatedInstanceAsync(cancellationToken).ConfigureAwait(false);

            await using var conn = new SqlConnection(_isolatedMasterConnectionString);
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "RESTORE FILELISTONLY FROM DISK = @Path";
            cmd.Parameters.AddWithValue("@Path", backupFilePath);

            string? dataName = null;
            string? logName = null;
            long totalSize = 0;

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var logicalName = reader["LogicalName"]?.ToString();
                var fileType = reader["Type"]?.ToString();
                var size = reader["Size"] is long s ? s : 0L;
                totalSize += size;

                if (string.Equals(fileType, "D", StringComparison.OrdinalIgnoreCase))
                    dataName ??= logicalName;
                else if (string.Equals(fileType, "L", StringComparison.OrdinalIgnoreCase))
                    logName ??= logicalName;
            }

            if (string.IsNullOrEmpty(dataName))
            {
                return new LegacyBackupInspection(backupFilePath, false, null, null, totalSize, "ساختار فایل بکاپ معتبر نیست یا دیتابیس داده ندارد.");
            }

            return new LegacyBackupInspection(backupFilePath, true, dataName, logName, totalSize);
        }
        catch (Exception ex)
        {
            return new LegacyBackupInspection(backupFilePath, false, null, null, 0, $"خطا در بررسی فایل .bak روی نمونه ایزوله: {ex.Message}");
        }
    }

    public async Task<MigrationSummaryReport> ImportFromBackupAsync(
        string backupFilePath,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        var inspection = await InspectBackupAsync(backupFilePath, cancellationToken).ConfigureAwait(false);
        if (!inspection.IsValid)
        {
            return new MigrationSummaryReport(dryRun, false, 0, 0, 0, 0, 0, Array.Empty<string>(), inspection.ErrorMessage);
        }

        const string tempStageDb = "ClubOS_LegacyStage";
        try
        {
            await RestoreToTempStagingAsync(backupFilePath, tempStageDb, inspection.LogicalDataName!, inspection.LogicalLogName, cancellationToken).ConfigureAwait(false);
            return await ImportFromStagingDatabaseAsync(tempStageDb, dryRun, syncActiveLockers: !ClubOsOwnsLockers, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return new MigrationSummaryReport(dryRun, false, 0, 0, 0, 0, 0, Array.Empty<string>(), $"خطا در بازیابی موقت بکاپ برنا: {ex.Message}");
        }
        finally
        {
            await DropDatabaseQuietlyAsync(tempStageDb).ConfigureAwait(false);
        }
    }

    /// <summary>وقتی ClubOS کمدهای واقعی را کنترل می‌کند، بکاپ برنا حق آزاد/رزرو/فعال کردن کمد را ندارد.</summary>
    public bool ClubOsOwnsLockers { get; set; }

    public Task<MigrationSummaryReport> ImportFromStagingDatabaseAsync(
        string stagingDbName,
        bool dryRun,
        CancellationToken cancellationToken = default)
        => ImportFromStagingDatabaseAsync(stagingDbName, dryRun, syncActiveLockers: false, cancellationToken);

    public async Task<MigrationSummaryReport> ImportFromStagingDatabaseAsync(
        string stagingDbName,
        bool dryRun,
        bool syncActiveLockers,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(stagingDbName) ||
            string.Equals(stagingDbName.Trim(), "club", StringComparison.OrdinalIgnoreCase))
        {
            return new MigrationSummaryReport(dryRun, false, 0, 0, 0, 0, 0, Array.Empty<string>(),
                "محافظ ایمنی فعال است: خواندن مستقیم از دیتابیس تولیدی 'club' مجاز نیست. از دیتابیس ایزوله 'club_compat160' یا فایل .bak استفاده کنید.");
        }

        if (_targetDbFactory is null)
        {
            return new MigrationSummaryReport(dryRun, false, 0, 0, 0, 0, 0, Array.Empty<string>(),
                "TargetDbFactory تنظیم نشده است.");
        }

        var warnings = new List<string>();
        try
        {
            await EnsureIsolatedInstanceAsync(cancellationToken).ConfigureAwait(false);

            var stageConnStr = new SqlConnectionStringBuilder(_isolatedMasterConnectionString)
            {
                InitialCatalog = stagingDbName.Trim()
            }.ConnectionString;

            await using var src = new SqlConnection(stageConnStr);
            await src.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var db = await _targetDbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

            // 1. Read source counts & tables
            var sportRows = await ReadSportsAsync(src, cancellationToken).ConfigureAwait(false);
            var memberRows = await ReadMembersAsync(src, cancellationToken).ConfigureAwait(false);
            var extraFingerRows = await ReadExtraMemberFingersAsync(src, cancellationToken).ConfigureAwait(false);
            var usedByFee = await ReadAttendanceCountsByFeeAsync(src, cancellationToken).ConfigureAwait(false);
            var feeRows = await ReadFeesAsync(src, cancellationToken).ConfigureAwait(false);
            var lockerRows = await ReadLockersAsync(src, cancellationToken).ConfigureAwait(false);
            var entranceCount = await CountEntrancesAsync(src, cancellationToken).ConfigureAwait(false);

            if (dryRun)
            {
                warnings.Add($"حالت آزمایشی (Dry-Run) روی '{stagingDbName}' با موفقیت بررسی شد؛ هیچ تغییری در دیتابیس ذخیره نشد.");
                warnings.Add($"تعداد قالب‌های اثرانگشت ۴۹۸ بایتی آماده انتقال: {memberRows.Count(m => m.FingerPrintFeature is { Length: > 0 })}");
                return new MigrationSummaryReport(
                    IsDryRun: true,
                    Succeeded: true,
                    MembersProcessed: memberRows.Count,
                    SubscriptionsProcessed: feeRows.Count,
                    AttendancesProcessed: entranceCount,
                    LockersProcessed: lockerRows.Count,
                    PaymentsProcessed: feeRows.Count(f => f.TotalFeesToman > 0),
                    Warnings: warnings);
            }

            // 2. Import MembershipPlans (tbl_Sport)
            var existingPlans = await db.MembershipPlans.ToListAsync(cancellationToken).ConfigureAwait(false);
            var planByLegacyId = existingPlans
                .Where(p => p.LegacyPlanId.HasValue)
                .ToDictionary(p => p.LegacyPlanId!.Value, p => p);

            foreach (var sp in sportRows)
            {
                if (planByLegacyId.ContainsKey(sp.SportId)) continue;
                var title = PersianDateHelper.NormalizePersianText(sp.SportName);
                if (string.IsNullOrWhiteSpace(title)) title = $"پلن {sp.SportId}";

                var matchByTitle = existingPlans.FirstOrDefault(p =>
                    string.Equals(PersianDateHelper.NormalizePersianText(p.Title), title, StringComparison.OrdinalIgnoreCase));

                if (matchByTitle is not null && !matchByTitle.LegacyPlanId.HasValue)
                {
                    matchByTitle.LegacyPlanId = sp.SportId;
                    planByLegacyId[sp.SportId] = matchByTitle;
                    continue;
                }

                var newPlan = new MembershipPlan
                {
                    LegacyPlanId = sp.SportId,
                    Title = title,
                    DurationDays = Math.Max(1, (int)Math.Round(sp.DurationMonths * 30.0)),
                    TotalSessions = sp.SessionsInMonth > 0 ? sp.SessionsInMonth : 26,
                    PriceIrr = (long)Math.Round(Math.Max(0m, sp.MonthCostToman) * 10m),
                    IsActive = sp.Active
                };
                db.MembershipPlans.Add(newPlan);
                existingPlans.Add(newPlan);
                planByLegacyId[sp.SportId] = newPlan;
            }
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            // 3. Import & Reconcile Members & 498-byte Fingerprints (tbl_Members + tbl_memberFinger)
            var existingMembers = await db.Members
                .Include(m => m.Fingerprints)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var memberByLegacyId = existingMembers
                .Where(m => m.LegacyMemberId.HasValue)
                .ToDictionary(m => m.LegacyMemberId!.Value, m => m);
            var usedCodes = new HashSet<string>(existingMembers.Select(m => m.MemberCode), StringComparer.OrdinalIgnoreCase);

            // Phase 3a: Release stale or reassigned legacy slot-1 TerminalFingerprintIds before assigning new/updated IDs
            // so unique index IX_MemberFingerprints_TerminalFingerprintId never collides when Borna reuses a freed FingerPrintID.
            var legacyRowById = memberRows.ToDictionary(r => r.LegacyId);
            var needFlushRelease = false;
            foreach (var already in existingMembers)
            {
                if (!already.LegacyMemberId.HasValue || !legacyRowById.TryGetValue(already.LegacyMemberId.Value, out var mr))
                {
                    continue;
                }

                var hasLegacyFp = (mr.FingerPrintFeature is { Length: > 0 }) || (mr.FingerPrintId is > 0);
                int? desiredId = mr.FingerPrintId is > 0 ? mr.FingerPrintId : null;
                var slot1 = already.Fingerprints.FirstOrDefault(f => f.SlotIndex == 1);

                if (!hasLegacyFp)
                {
                    if (slot1 is not null)
                    {
                        db.MemberFingerprints.Remove(slot1);
                        already.Fingerprints.Remove(slot1);
                        needFlushRelease = true;
                    }

                    var remainingPrimary = already.Fingerprints.OrderBy(f => f.SlotIndex).FirstOrDefault();
                    if (already.FingerprintSlotId != remainingPrimary?.TerminalFingerprintId ||
                        already.FingerprintTemplate != remainingPrimary?.TemplateBytes)
                    {
                        already.FingerprintSlotId = remainingPrimary?.TerminalFingerprintId;
                        already.FingerprintTemplate = remainingPrimary?.TemplateBytes;
                        needFlushRelease = true;
                    }
                }
                else if (slot1 is not null && slot1.TerminalFingerprintId.HasValue && slot1.TerminalFingerprintId != desiredId)
                {
                    slot1.TerminalFingerprintId = null;
                    already.FingerprintSlotId = null;
                    needFlushRelease = true;
                }
            }

            if (needFlushRelease)
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            var usedTerminalFpIds = new HashSet<int>(
                await db.MemberFingerprints
                    .Where(f => f.TerminalFingerprintId.HasValue)
                    .Select(f => f.TerminalFingerprintId!.Value)
                    .ToListAsync(cancellationToken).ConfigureAwait(false));

            var membersImported = 0;
            foreach (var mr in memberRows)
            {
                var hasFpBytes = mr.FingerPrintFeature is { Length: > 0 };
                int? desiredId = mr.FingerPrintId is > 0 ? mr.FingerPrintId : null;
                if (memberByLegacyId.TryGetValue(mr.LegacyId, out var already))
                {
                    already.Status = mr.Active ? MemberStatus.Active : MemberStatus.Archived;

                    // Phase 3b: Ensure all legacy fingerprints (slot 1 from tbl_Members + slots 1..3 from tbl_memberFinger) are 100% synced.
                    if (hasFpBytes || desiredId.HasValue)
                    {
                        var slot1 = already.Fingerprints.FirstOrDefault(f => f.SlotIndex == 1);
                        int? syncedId = null;
                        if (desiredId.HasValue)
                        {
                            if (slot1?.TerminalFingerprintId == desiredId.Value || usedTerminalFpIds.Add(desiredId.Value))
                            {
                                syncedId = desiredId.Value;
                            }
                        }

                        if (syncedId.HasValue)
                        {
                            already.FingerprintSlotId = syncedId;
                        }
                        if (hasFpBytes)
                        {
                            already.FingerprintTemplate = mr.FingerPrintFeature;
                        }

                        if (slot1 is null)
                        {
                            already.Fingerprints.Add(new MemberFingerprint
                            {
                                SlotIndex = 1,
                                FingerLabel = "شست راست (برنا)",
                                TerminalFingerprintId = syncedId,
                                TemplateBytes = mr.FingerPrintFeature,
                                EnrolledAtUtc = already.CreatedAtUtc
                            });
                        }
                        else
                        {
                            if (syncedId.HasValue && slot1.TerminalFingerprintId != syncedId)
                            {
                                slot1.TerminalFingerprintId = syncedId;
                            }
                            if (hasFpBytes && (slot1.TemplateBytes is null || !slot1.TemplateBytes.AsSpan().SequenceEqual(mr.FingerPrintFeature!)))
                            {
                                slot1.TemplateBytes = mr.FingerPrintFeature;
                            }
                        }
                    }
                    AttachExtraMemberFingers(already, extraFingerRows.GetValueOrDefault(mr.LegacyId));
                    continue;
                }

                var first = PersianDateHelper.NormalizePersianText(mr.FirstName);
                var last = PersianDateHelper.NormalizePersianText(mr.LastName);
                if (string.IsNullOrWhiteSpace(first)) first = "عضو";
                if (string.IsNullOrWhiteSpace(last)) last = mr.LegacyId.ToString(CultureInfo.InvariantCulture);

                var baseNum = mr.MemberNumber > 0 ? mr.MemberNumber : mr.LegacyId;
                var code = $"M-{baseNum:D5}";
                if (!usedCodes.Add(code))
                {
                    code = $"M-{mr.LegacyId:D5}-L";
                    usedCodes.Add(code);
                }

                int? cleanTerminalFpId = null;
                if (mr.FingerPrintId.HasValue && mr.FingerPrintId.Value > 0 && usedTerminalFpIds.Add(mr.FingerPrintId.Value))
                {
                    cleanTerminalFpId = mr.FingerPrintId.Value;
                }

                var member = new Member
                {
                    LegacyMemberId = mr.LegacyId,
                    MemberCode = code,
                    FirstName = first,
                    LastName = last,
                    PhoneNumber = CleanDigits(mr.Mobile) ?? CleanDigits(mr.Phone),
                    NationalCode = CleanDigits(mr.NationalId),
                    CardNumber = CleanDigits(mr.CardNumber),
                    Gender = mr.Sex == 2 ? Gender.Female : Gender.Male,
                    BirthDate = mr.BirthDate,
                    FingerprintSlotId = cleanTerminalFpId,
                    FingerprintTemplate = mr.FingerPrintFeature,
                    Status = mr.Active ? MemberStatus.Active : MemberStatus.Archived,
                    HasInsurance = mr.HasInsurance,
                    InsuranceStartDate = mr.InsuranceStartDate,
                    Notes = string.IsNullOrWhiteSpace(mr.Description) ? null : PersianDateHelper.NormalizePersianText(mr.Description),
                    CreatedAtUtc = mr.CreatedDate?.ToUniversalTime() ?? DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                };

                if (hasFpBytes || cleanTerminalFpId.HasValue)
                {
                    member.Fingerprints.Add(new MemberFingerprint
                    {
                        SlotIndex = 1,
                        FingerLabel = "شست راست (برنا)",
                        TerminalFingerprintId = cleanTerminalFpId,
                        TemplateBytes = mr.FingerPrintFeature,
                        EnrolledAtUtc = member.CreatedAtUtc
                    });
                }
                AttachExtraMemberFingers(member, extraFingerRows.GetValueOrDefault(mr.LegacyId));

                db.Members.Add(member);
                memberByLegacyId[mr.LegacyId] = member;
                membersImported++;
            }
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            // 4. Import Subscriptions & Payments (tbl_Fees)
            var knownSubsByFee = await db.MemberSubscriptions
                .Where(s => s.LegacyFeeId.HasValue)
                .ToDictionaryAsync(s => s.LegacyFeeId!.Value, cancellationToken).ConfigureAwait(false);

            var subByLegacyFeeId = knownSubsByFee.ToDictionary(kv => kv.Key, kv => kv.Value.Id);

            var subsImported = 0;
            var paymentsImported = 0;
            var newSubs = new List<(int LegacyFeeId, MemberSubscription Sub, long PaidIrr, PaymentMethod Method, string Desc, DateTime PaidAtUtc)>();

            foreach (var f in feeRows)
            {
                if (!memberByLegacyId.TryGetValue(f.LegacyMemberId, out var mem)) continue;

                var startDate = ParseLegacyDate(f.FeesApplyDate, f.ReceiptDateShamsi, f.ReceiptDateEn);
                var days = Math.Max(1, (int)Math.Round(Math.Max(0.1, f.DurationMonths) * 30.0)) + Math.Max(0, f.AdditionalDays);
                var endDate = startDate.AddDays(days);

                planByLegacyId.TryGetValue(f.SportId, out var matchedPlan);
                var totalSessions = f.SessionInMonth > 0 ? f.SessionInMonth : (matchedPlan?.TotalSessions ?? 26);
                var used = Math.Min(totalSessions, usedByFee.GetValueOrDefault(f.FeeId, 0));

                var paidIrr = (long)Math.Round(Math.Max(0m, f.TotalFeesToman) * 10m);
                var discountIrr = (long)Math.Round(Math.Max(0m, f.DiscountToman) * 10m);
                var debtIrr = (long)Math.Round(Math.Max(0m, f.RemainingToman) * 10m);
                var totalIrr = paidIrr + discountIrr + debtIrr;

                var status = SubscriptionStatus.Active;
                if (used >= totalSessions) status = SubscriptionStatus.Completed;
                else if (endDate.Date < PersianDateHelper.TehranToday) status = SubscriptionStatus.Expired;

                if (knownSubsByFee.TryGetValue(f.FeeId, out var known))
                {
                    // قبلاً ردیف موجود رد می‌شد و جلسه/بدهی بعد از اولین ورود داده هرگز تازه نمی‌شد.
                    // فقط رو به جلو، تا جلسه یا پرداختی که در ClubOS ثبت شده گم نشود.
                    known.UsedSessions = Math.Max(known.UsedSessions, used);
                    known.PaidAmountIrr = Math.Max(known.PaidAmountIrr, paidIrr);
                    known.DiscountIrr = Math.Max(known.DiscountIrr, discountIrr);
                    if (endDate > known.EndDate) known.EndDate = endDate;
                    if (known.Status is SubscriptionStatus.Active or SubscriptionStatus.Completed or SubscriptionStatus.Expired)
                    {
                        known.Status = known.RemainingSessions <= 0 ? SubscriptionStatus.Completed
                            : known.EndDate.Date < PersianDateHelper.TehranToday ? SubscriptionStatus.Expired
                            : SubscriptionStatus.Active;
                    }
                    continue;
                }

                var sub = new MemberSubscription
                {
                    LegacyFeeId = f.FeeId,
                    MemberId = mem.Id,
                    PlanId = matchedPlan?.Id,
                    StartDate = startDate,
                    EndDate = endDate,
                    TotalSessions = totalSessions,
                    UsedSessions = used,
                    TotalAmountIrr = totalIrr,
                    PaidAmountIrr = paidIrr,
                    DiscountIrr = discountIrr,
                    Status = status,
                    CreatedAtUtc = ToUtcFromTehran(startDate)
                };

                db.MemberSubscriptions.Add(sub);
                newSubs.Add((f.FeeId, sub, paidIrr, f.PayWithPos ? PaymentMethod.CardPos : PaymentMethod.Cash,
                    string.IsNullOrWhiteSpace(f.SportName) ? "شهریه انتقالی از برنا" : PersianDateHelper.NormalizePersianText(f.SportName),
                    ToUtcFromTehran(startDate)));
                subsImported++;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            var existingPaymentLegacyIds = new HashSet<long>(
                await db.PaymentTransactions
                    .Where(p => p.LegacyTransactionId.HasValue)
                    .Select(p => p.LegacyTransactionId!.Value)
                    .ToListAsync(cancellationToken).ConfigureAwait(false));

            foreach (var item in newSubs)
            {
                subByLegacyFeeId[item.LegacyFeeId] = item.Sub.Id;
                if (item.PaidIrr > 0 && !existingPaymentLegacyIds.Contains(item.LegacyFeeId))
                {
                    db.PaymentTransactions.Add(new PaymentTransaction
                    {
                        LegacyTransactionId = item.LegacyFeeId,
                        MemberId = item.Sub.MemberId,
                        SubscriptionId = item.Sub.Id,
                        AmountIrr = item.PaidIrr,
                        Method = item.Method,
                        Category = PaymentCategory.MembershipFee,
                        Description = item.Desc,
                        PaidAtUtc = item.PaidAtUtc
                    });
                    paymentsImported++;
                }
            }
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            // 5. Import AttendanceRecords (tbl_Entrance) in fast 2000-row batches
            var existingEntranceIds = new HashSet<long>(
                await db.AttendanceRecords
                    .Where(a => a.LegacyEntranceId.HasValue)
                    .Select(a => a.LegacyEntranceId!.Value)
                    .ToListAsync(cancellationToken).ConfigureAwait(false));

            var attendancesImported = await ImportEntrancesBatchedAsync(
                src, db, memberByLegacyId, subByLegacyFeeId, existingEntranceIds, cancellationToken).ConfigureAwait(false);

            // 6. Sync Lockers & Board Mapping (tbl_LockerMapping + tbl_Locker)
            var lockersUpdated = 0;
            var activeSynced = 0;
            var boardsBySuffix = (await db.LockerBoards.ToListAsync(cancellationToken).ConfigureAwait(false))
                .ToDictionary(b => b.IpAddress.Split('.').LastOrDefault() ?? "", b => b, StringComparer.Ordinal);
            var lockerMappings = await ReadLockerMappingsAsync(src, cancellationToken).ConfigureAwait(false);

            var targetLockers = await db.Lockers.ToDictionaryAsync(l => l.LockerNumber, l => l, cancellationToken).ConfigureAwait(false);
            foreach (var map in lockerMappings)
            {
                if (!targetLockers.TryGetValue(map.LockerNumber, out var target)) continue;
                if (boardsBySuffix.TryGetValue(map.ControllerSuffix.ToString(CultureInfo.InvariantCulture), out var matchedBoard))
                {
                    target.BoardId = matchedBoard.Id;
                }
                if (map.PortOneBased is >= 1 and <= 16)
                {
                    target.BoardPortZeroBased = map.PortOneBased - 1;
                }
            }

            var activeAssignmentsByLockerId = syncActiveLockers
                ? (await db.LockerAssignments.Where(a => a.IsActive).ToListAsync(cancellationToken).ConfigureAwait(false))
                    .GroupBy(a => a.LockerId)
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.AssignedAtUtc).ToList())
                : new Dictionary<int, List<LockerAssignment>>();

            var closedStale = 0;
            foreach (var lk in lockerRows.Where(_ => !ClubOsOwnsLockers))
            {
                if (!targetLockers.TryGetValue(lk.LockerNumber, out var target)) continue;
                target.IsEnabled = lk.IsActive;
                if (lk.ReservedForLegacyMemberId.HasValue &&
                    memberByLegacyId.TryGetValue(lk.ReservedForLegacyMemberId.Value, out var resMember))
                {
                    target.ReservedForMemberId = resMember.Id;
                }
                else
                {
                    target.ReservedForMemberId = null;
                }

                if (syncActiveLockers)
                {
                    Member? occMember = null;
                    var isOccupiedInBorna =
                        lk.IsActive &&
                        lk.OccupiedLegacyMemberId.HasValue &&
                        string.IsNullOrWhiteSpace(lk.ReleaseTime) &&
                        memberByLegacyId.TryGetValue(lk.OccupiedLegacyMemberId.Value, out occMember);

                    activeAssignmentsByLockerId.TryGetValue(target.Id, out var openList);
                    var releaseUtc = !string.IsNullOrWhiteSpace(lk.ReleaseTime)
                        ? CombineTehranDateAndTimeToUtc(lk.AllocateDate?.Date ?? PersianDateHelper.TehranToday, lk.ReleaseTime)
                        : DateTime.UtcNow;

                    if (!isOccupiedInBorna)
                    {
                        if (openList is { Count: > 0 })
                        {
                            foreach (var a in openList)
                            {
                                a.IsActive = false;
                                a.ReleasedAtUtc = releaseUtc;
                                a.ReleaseReason = "آزادسازی همگام از بکاپ برنا";
                                closedStale++;
                            }
                        }
                    }
                    else
                    {
                        var assignedUtc = CombineTehranDateAndTimeToUtc(lk.AllocateDate?.Date ?? PersianDateHelper.TehranToday, lk.AllocateTime);
                        var keep = openList?.FirstOrDefault(a => a.MemberId == occMember!.Id);
                        if (openList is { Count: > 0 })
                        {
                            foreach (var a in openList)
                            {
                                if (keep is not null && a.Id == keep.Id) continue;
                                a.IsActive = false;
                                a.ReleasedAtUtc = DateTime.UtcNow;
                                a.ReleaseReason = "آزادسازی/جابه‌جایی همگام از بکاپ برنا";
                                closedStale++;
                            }
                        }
                        if (keep is null)
                        {
                            db.LockerAssignments.Add(new LockerAssignment
                            {
                                LockerId = target.Id,
                                MemberId = occMember!.Id,
                                AssignedAtUtc = assignedUtc,
                                IsActive = true
                            });
                            activeSynced++;
                        }
                    }
                }

                lockersUpdated++;
            }

            var syncNote = syncActiveLockers ? $" ({activeSynced} کمد اشغال همگام و {closedStale} کمد آزاد/بسته شد)" : "";
            db.AuditLogs.Add(new AuditLog
            {
                Category = "Migration",
                Action = "BornaDataImported",
                Details = $"انتقال از '{stagingDbName}': {membersImported} عضو، {subsImported} اشتراک، {attendancesImported} تردد، {paymentsImported} پرداخت، {lockersUpdated} کمد{syncNote}."
            });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            warnings.Add($"انتقال پاک و ایزوله از '{stagingDbName}' به 'ClubOS_Dev' با موفقیت کامل شد.");
            return new MigrationSummaryReport(
                IsDryRun: false,
                Succeeded: true,
                MembersProcessed: membersImported,
                SubscriptionsProcessed: subsImported,
                AttendancesProcessed: attendancesImported,
                LockersProcessed: lockersUpdated,
                PaymentsProcessed: paymentsImported,
                Warnings: warnings);
        }
        catch (Exception ex)
        {
            return new MigrationSummaryReport(dryRun, false, 0, 0, 0, 0, 0, warnings, $"خطا در مهاجرت داده از برنا: {ex.Message}");
        }
    }

    private async Task EnsureIsolatedInstanceAsync(CancellationToken ct)
    {
        await using var conn = new SqlConnection(_isolatedMasterConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT CAST(SERVERPROPERTY('InstanceName') AS nvarchar(128))";
        var instance = (await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))?.ToString() ?? string.Empty;
        if (!string.Equals(instance, "BORNA_TEST", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"محافظ ایمنی: مهاجرت فقط روی نمونه ایزوله 'BORNA_TEST' مجاز است (نمونه فعلی: '{instance}').");
        }
    }

    private async Task RestoreToTempStagingAsync(string bakPath, string dbName, string dataName, string? logName, CancellationToken ct)
    {
        await using var conn = new SqlConnection(_isolatedMasterConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);

        string? dataDir = null;
        string? logDir = null;
        await using (var pathCmd = conn.CreateCommand())
        {
            pathCmd.CommandText = """
                SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(512)),
                       CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(512))
                """;
            await using var r = await pathCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                dataDir = r.IsDBNull(0) ? null : r.GetString(0)?.Trim();
                logDir = r.IsDBNull(1) ? null : r.GetString(1)?.Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(dataDir))
        {
            dataDir = Path.Combine(Path.GetTempPath(), "ClubOS_Stage");
            Directory.CreateDirectory(dataDir);
        }
        if (string.IsNullOrWhiteSpace(logDir))
        {
            logDir = dataDir;
        }

        var mdf = Path.Combine(dataDir, $"{dbName}.mdf");
        var ldf = Path.Combine(logDir, $"{dbName}_log.ldf");

        var moveLog = string.IsNullOrWhiteSpace(logName) ? "" : $", MOVE N'{logName.Replace("'", "''")}' TO N'{ldf.Replace("'", "''")}'";
        var sql = $"""
            IF DB_ID(N'{dbName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{dbName}];
            END
            RESTORE DATABASE [{dbName}] FROM DISK = @Path
            WITH REPLACE, MOVE N'{dataName.Replace("'", "''")}' TO N'{mdf.Replace("'", "''")}'{moveLog};
            """;

        await using var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 240;
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("@Path", bakPath);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private async Task DropDatabaseQuietlyAsync(string dbName)
    {
        try
        {
            await using var conn = new SqlConnection(_isolatedMasterConnectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                IF DB_ID(N'{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END
                """;
            await cmd.ExecuteNonQueryAsync();
        }
        catch { }
    }

    private static async Task<List<(int SportId, string SportName, decimal MonthCostToman, double DurationMonths, int SessionsInMonth, bool Active)>> ReadSportsAsync(SqlConnection conn, CancellationToken ct)
    {
        var list = new List<(int, string, decimal, double, int, bool)>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT sportID, SportName, MonthCost, duration, SessionInMonth, active FROM dbo.tbl_Sport";
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add((
                r.GetInt32(0),
                r.IsDBNull(1) ? "" : r.GetString(1),
                r.IsDBNull(2) ? 0m : r.GetDecimal(2),
                r.IsDBNull(3) ? 1.0 : Convert.ToDouble(r.GetValue(3)),
                r.IsDBNull(4) ? 26 : r.GetInt32(4),
                !r.IsDBNull(5) && r.GetBoolean(5)));
        }
        return list;
    }

    private static async Task<List<LegacyMemberRow>> ReadMembersAsync(SqlConnection conn, CancellationToken ct)
    {
        var list = new List<LegacyMemberRow>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT MemberID_int, MemberNumber, Fname_nvc, Lname_nvc, Phone_nvc, Mobile, NationalID,
                   sex, BirthDate, CreateDate_nvc, Insurance_bit, InsuranceStartDate, Description,
                   Active, MemberCardNumber, FingerPrintFeature, FingerPrintID
            FROM dbo.tbl_Members
            ORDER BY MemberID_int
            """;
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new LegacyMemberRow(
                LegacyId: r.GetInt32(0),
                MemberNumber: r.IsDBNull(1) ? 0 : r.GetInt32(1),
                FirstName: r.IsDBNull(2) ? "" : r.GetString(2),
                LastName: r.IsDBNull(3) ? "" : r.GetString(3),
                Phone: r.IsDBNull(4) ? null : r.GetString(4),
                Mobile: r.IsDBNull(5) ? null : r.GetString(5),
                NationalId: r.IsDBNull(6) ? null : r.GetString(6),
                Sex: r.IsDBNull(7) ? 1 : r.GetInt32(7),
                BirthDate: r.IsDBNull(8) ? null : r.GetDateTime(8),
                CreatedDate: r.IsDBNull(9) ? null : r.GetDateTime(9),
                HasInsurance: !r.IsDBNull(10) && r.GetBoolean(10),
                InsuranceStartDate: r.IsDBNull(11) ? null : r.GetDateTime(11),
                Description: r.IsDBNull(12) ? null : r.GetString(12),
                Active: r.IsDBNull(13) || r.GetBoolean(13),
                CardNumber: r.IsDBNull(14) ? null : r.GetString(14),
                FingerPrintFeature: r.IsDBNull(15) ? null : (byte[])r.GetValue(15),
                FingerPrintId: r.IsDBNull(16) ? null : r.GetInt32(16)));
        }
        return list;
    }

    private static async Task<Dictionary<int, List<(string Label, byte[]? Bytes)>>> ReadExtraMemberFingersAsync(SqlConnection conn, CancellationToken ct)
    {
        var map = new Dictionary<int, List<(string Label, byte[]? Bytes)>>();
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                IF OBJECT_ID(N'dbo.tbl_memberFinger', N'U') IS NOT NULL
                BEGIN
                    SELECT MemberID_int, Description, FingerPrint
                    FROM dbo.tbl_memberFinger
                    WHERE MemberID_int IS NOT NULL AND FingerPrint IS NOT NULL AND DATALENGTH(FingerPrint) > 0
                    ORDER BY MemberID_int
                END
                """;
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var mid = r.GetInt32(0);
                var lbl = r.IsDBNull(1) ? string.Empty : PersianDateHelper.NormalizePersianText(r.GetString(1));
                var bytes = r.IsDBNull(2) ? null : (byte[])r.GetValue(2);
                if (bytes is not { Length: > 0 }) continue;
                if (!map.TryGetValue(mid, out var items))
                {
                    items = [];
                    map[mid] = items;
                }
                items.Add((lbl, bytes));
            }
        }
        catch
        {
            // Older Borna backups without tbl_memberFinger continue cleanly.
        }
        return map;
    }

    private static void AttachExtraMemberFingers(Member member, List<(string Label, byte[]? Bytes)>? extra)
    {
        if (extra is null || extra.Count == 0) return;
        foreach (var (lbl, bytes) in extra)
        {
            if (bytes is not { Length: > 0 }) continue;
            // Skip duplicate byte array if already added in slot 1.
            if (member.Fingerprints.Any(f => f.TemplateBytes is { Length: > 0 } b && b.AsSpan().SequenceEqual(bytes)))
                continue;

            int? freeSlot = null;
            for (var s = 1; s <= 3; s++)
            {
                if (!member.Fingerprints.Any(f => f.SlotIndex == s))
                {
                    freeSlot = s;
                    break;
                }
            }
            if (!freeSlot.HasValue) break;

            var defaultLbl = freeSlot.Value switch
            {
                1 => "شست راست (برنا)",
                2 => "اشاره راست (برنا)",
                _ => "اشاره چپ (برنا)"
            };

            member.Fingerprints.Add(new MemberFingerprint
            {
                SlotIndex = freeSlot.Value,
                FingerLabel = string.IsNullOrWhiteSpace(lbl) ? defaultLbl : lbl,
                TerminalFingerprintId = null,
                TemplateBytes = bytes,
                EnrolledAtUtc = member.CreatedAtUtc
            });
        }
    }

    private static async Task<Dictionary<int, int>> ReadAttendanceCountsByFeeAsync(SqlConnection conn, CancellationToken ct)
    {
        var map = new Dictionary<int, int>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT feesID, COUNT(*) FROM dbo.tbl_Entrance WHERE feesID IS NOT NULL GROUP BY feesID";
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            map[r.GetInt32(0)] = r.GetInt32(1);
        }
        return map;
    }

    private static async Task<List<LegacyFeeRow>> ReadFeesAsync(SqlConnection conn, CancellationToken ct)
    {
        var list = new List<LegacyFeeRow>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT FeesID_int, MemberID_int, ReceiptDate_nvc, ReceiptDate_en, FeesApplyDate,
                   totalFees, takhfif, Baghimandeh, SessionInMonth, duration, AdditionalDays,
                   PayWithPos, Sport, sportName
            FROM dbo.tbl_Fees
            ORDER BY FeesID_int
            """;
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new LegacyFeeRow(
                FeeId: r.GetInt32(0),
                LegacyMemberId: r.GetInt32(1),
                ReceiptDateShamsi: r.IsDBNull(2) ? null : r.GetString(2),
                ReceiptDateEn: r.IsDBNull(3) ? null : r.GetDateTime(3),
                FeesApplyDate: r.IsDBNull(4) ? null : r.GetString(4),
                TotalFeesToman: r.IsDBNull(5) ? 0m : r.GetDecimal(5),
                DiscountToman: r.IsDBNull(6) ? 0m : r.GetDecimal(6),
                RemainingToman: r.IsDBNull(7) ? 0m : r.GetDecimal(7),
                SessionInMonth: r.IsDBNull(8) ? 26 : r.GetInt32(8),
                DurationMonths: r.IsDBNull(9) ? 1.0 : Convert.ToDouble(r.GetValue(9)),
                AdditionalDays: r.IsDBNull(10) ? 0 : r.GetInt32(10),
                PayWithPos: !r.IsDBNull(11) && r.GetBoolean(11),
                SportId: r.IsDBNull(12) ? 0 : r.GetInt32(12),
                SportName: r.IsDBNull(13) ? null : r.GetString(13)));
        }
        return list;
    }

    private static async Task<List<(int LockerNumber, bool IsActive, int? ReservedForLegacyMemberId, int? OccupiedLegacyMemberId, DateTime? AllocateDate, string? AllocateTime, string? ReleaseTime)>> ReadLockersAsync(SqlConnection conn, CancellationToken ct)
    {
        var list = new List<(int, bool, int?, int?, DateTime?, string?, string?)>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT lockerId, isActive, ReservedFor, memberId, allocateDate, allocateTime, releaseTime FROM dbo.tbl_Locker ORDER BY lockerId";
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            var num = r.GetInt32(0);
            var active = r.IsDBNull(1) || r.GetBoolean(1);
            var resFor = r.IsDBNull(2) ? (int?)null : r.GetInt32(2);
            if (resFor <= 0) resFor = null;
            var occMem = r.IsDBNull(3) ? (int?)null : r.GetInt32(3);
            if (occMem <= 0) occMem = null;
            DateTime? allocDate = r.IsDBNull(4) ? null : r.GetDateTime(4);
            var allocTime = r.IsDBNull(5) ? null : r.GetString(5);
            var releaseTime = r.IsDBNull(6) ? null : r.GetString(6);
            list.Add((num, active, resFor, occMem, allocDate, allocTime, releaseTime));
        }
        return list;
    }

    private static async Task<List<(int ControllerSuffix, int PortOneBased, int LockerNumber)>> ReadLockerMappingsAsync(SqlConnection conn, CancellationToken ct)
    {
        var list = new List<(int, int, int)>();
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT ControlerNumber, controlerPort, LockerNumber FROM dbo.tbl_LockerMapping WHERE LockerNumber IS NOT NULL";
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var ctrl = r.IsDBNull(0) ? 0 : r.GetInt32(0);
                var port = r.IsDBNull(1) ? 0 : r.GetInt32(1);
                var lk = r.IsDBNull(2) ? 0 : r.GetInt32(2);
                if (ctrl > 0 && port > 0 && lk > 0)
                {
                    list.Add((ctrl, port, lk));
                }
            }
        }
        catch
        {
            // Ignore when optional mapping table is absent.
        }
        return list;
    }

    private static async Task<int> CountEntrancesAsync(SqlConnection conn, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM dbo.tbl_Entrance";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false));
    }

    private static async Task<int> ImportEntrancesBatchedAsync(
        SqlConnection src,
        ClubOsDbContext db,
        Dictionary<int, Member> memberByLegacyId,
        Dictionary<int, int> subByLegacyFeeId,
        HashSet<long> existingEntranceIds,
        CancellationToken ct)
    {
        var openLegacyIds = new HashSet<long>(
            await db.AttendanceRecords.AsNoTracking()
                .Where(a => a.LegacyEntranceId.HasValue && a.ExitedAtUtc == null)
                .Select(a => a.LegacyEntranceId!.Value)
                .ToListAsync(ct).ConfigureAwait(false));
        var exitUpdates = new Dictionary<long, DateTime>();

        await using var cmd = src.CreateCommand();
        cmd.CommandTimeout = 180;
        cmd.CommandText = "SELECT EnterID, MemberID_Int, EnterDate, EnterTime, ExitTime, LockerNumber, feesID, EnterType FROM dbo.tbl_Entrance ORDER BY EnterID";

        var prevAutoDetect = db.ChangeTracker.AutoDetectChangesEnabled;
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var imported = 0;
        var batchCount = 0;

        try
        {
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var enterId = Convert.ToInt64(r.GetValue(0));
                if (existingEntranceIds.Contains(enterId))
                {
                    if (openLegacyIds.Contains(enterId))
                    {
                        var exStr = r.IsDBNull(4) ? null : r.GetString(4);
                        if (!string.IsNullOrWhiteSpace(exStr))
                        {
                            var edStr = r.IsDBNull(2) ? null : r.GetString(2);
                            var etStr = r.IsDBNull(3) ? null : r.GetString(3);
                            var dLocal = PersianDateHelper.TryParsePersianDate(edStr, out var dd) ? dd : PersianDateHelper.TehranToday;
                            var inUtc = CombineTehranDateAndTimeToUtc(dLocal, etStr);
                            var outUtc = CombineTehranDateAndTimeToUtc(dLocal, exStr);
                            if (outUtc < inUtc) outUtc = outUtc.AddDays(1);
                            exitUpdates[enterId] = outUtc;
                        }
                    }
                    continue;
                }

                var legMemId = r.IsDBNull(1) ? 0 : r.GetInt32(1);
                if (!memberByLegacyId.TryGetValue(legMemId, out var mem)) continue;

                var enterDateStr = r.IsDBNull(2) ? null : r.GetString(2);
                var enterTimeStr = r.IsDBNull(3) ? null : r.GetString(3);
                var exitTimeStr = r.IsDBNull(4) ? null : r.GetString(4);
                var lockerNum = r.IsDBNull(5) ? (int?)null : r.GetInt32(5);
                if (lockerNum <= 0) lockerNum = null;
                var feeId = r.IsDBNull(6) ? (int?)null : r.GetInt32(6);
                int? subId = feeId.HasValue && subByLegacyFeeId.TryGetValue(feeId.Value, out var mappedSub) ? mappedSub : null;
                var enterType = r.IsDBNull(7) ? 1 : r.GetInt32(7);

                var dateLocal = PersianDateHelper.TryParsePersianDate(enterDateStr, out var d) ? d : PersianDateHelper.TehranToday;
                var enteredAtUtc = CombineTehranDateAndTimeToUtc(dateLocal, enterTimeStr);
                DateTime? exitedAtUtc = !string.IsNullOrWhiteSpace(exitTimeStr)
                    ? CombineTehranDateAndTimeToUtc(dateLocal, exitTimeStr)
                    : null;
                // برنا فقط ساعت خروج را نگه می‌دارد؛ اگر از ساعت ورود کوچک‌تر باشد یعنی بعد از نیمه‌شب خارج شده است.
                if (exitedAtUtc.HasValue && exitedAtUtc.Value < enteredAtUtc)
                {
                    exitedAtUtc = exitedAtUtc.Value.AddDays(1);
                }

                db.AttendanceRecords.Add(new AttendanceRecord
                {
                    LegacyEntranceId = enterId,
                    MemberId = mem.Id,
                    SubscriptionId = subId,
                    LockerNumber = lockerNum,
                    EnteredAtUtc = enteredAtUtc,
                    ExitedAtUtc = exitedAtUtc,
                    Direction = enterType == 2 ? AttendanceDirection.Exit : AttendanceDirection.Entry,
                    IsBlocked = false
                });

                imported++;
                batchCount++;
                if (batchCount >= 2000)
                {
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    db.ChangeTracker.Clear();
                    batchCount = 0;
                }
            }

            if (batchCount > 0)
            {
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                db.ChangeTracker.Clear();
            }

            if (exitUpdates.Count > 0)
            {
                db.ChangeTracker.AutoDetectChangesEnabled = true;
                var keys = exitUpdates.Keys.ToList();
                for (var i = 0; i < keys.Count; i += 500)
                {
                    var chunk = keys.Skip(i).Take(500).ToList();
                    var rowsToUpdate = await db.AttendanceRecords
                        .Where(a => a.LegacyEntranceId.HasValue && chunk.Contains(a.LegacyEntranceId.Value) && a.ExitedAtUtc == null)
                        .ToListAsync(ct).ConfigureAwait(false);
                    foreach (var row in rowsToUpdate)
                    {
                        if (row.LegacyEntranceId.HasValue && exitUpdates.TryGetValue(row.LegacyEntranceId.Value, out var outUtc))
                        {
                            row.ExitedAtUtc = outUtc;
                        }
                    }
                    if (rowsToUpdate.Count > 0)
                    {
                        await db.SaveChangesAsync(ct).ConfigureAwait(false);
                        db.ChangeTracker.Clear();
                    }
                }
            }
        }
        finally
        {
            db.ChangeTracker.AutoDetectChangesEnabled = prevAutoDetect;
        }

        return imported;
    }

    private static DateTime ParseLegacyDate(string? applyShamsi, string? receiptShamsi, DateTime? receiptEn)
    {
        if (PersianDateHelper.TryParsePersianDate(applyShamsi, out var d1)) return d1;
        if (PersianDateHelper.TryParsePersianDate(receiptShamsi, out var d2)) return d2;
        if (receiptEn.HasValue && receiptEn.Value.Year >= 1990) return receiptEn.Value.Date;
        return PersianDateHelper.TehranToday;
    }

    private static DateTime ToUtcFromTehran(DateTime tehranLocal)
        => DateTime.SpecifyKind(tehranLocal, DateTimeKind.Unspecified).AddHours(-3.5);

    private static DateTime CombineTehranDateAndTimeToUtc(DateTime tehranDate, string? timeStr)
    {
        if (!string.IsNullOrWhiteSpace(timeStr))
        {
            var norm = PersianDateHelper.NormalizeDigits(timeStr.Trim());
            if (TimeSpan.TryParse(norm, CultureInfo.InvariantCulture, out var ts))
            {
                return DateTime.SpecifyKind(tehranDate.Date.Add(ts), DateTimeKind.Unspecified).AddHours(-3.5);
            }
        }
        return ToUtcFromTehran(tehranDate.Date);
    }

    private static string? CleanDigits(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var norm = PersianDateHelper.NormalizeDigits(raw.Trim());
        return string.IsNullOrWhiteSpace(norm) ? null : norm;
    }

    private sealed record LegacyMemberRow(
        int LegacyId, int MemberNumber, string FirstName, string LastName,
        string? Phone, string? Mobile, string? NationalId, int Sex,
        DateTime? BirthDate, DateTime? CreatedDate, bool HasInsurance,
        DateTime? InsuranceStartDate, string? Description, bool Active,
        string? CardNumber, byte[]? FingerPrintFeature, int? FingerPrintId);

    private sealed record LegacyFeeRow(
        int FeeId, int LegacyMemberId, string? ReceiptDateShamsi, DateTime? ReceiptDateEn,
        string? FeesApplyDate, decimal TotalFeesToman, decimal DiscountToman, decimal RemainingToman,
        int SessionInMonth, double DurationMonths, int AdditionalDays, bool PayWithPos,
        int SportId, string? SportName);
}
