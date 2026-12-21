using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Utilities;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Infrastructure.Services;

public sealed class FinanceSplitService : IFinanceSplitService
{
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;

    public FinanceSplitService(IDbContextFactory<ClubOsDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task<SplitPaymentResult> RecordSplitPaymentAsync(RecordSplitPaymentRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            throw new ArgumentException("کلید یکتای تراکنش (IdempotencyKey) الزامی است.");
        }

        var key = request.IdempotencyKey.Trim();
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        var existing = await db.LedgerEntries
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.IdempotencyKey == key, ct)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            var existingGross = existing.ShahriehIrr + existing.RegistrationFeeIrr + existing.InsuranceFeeIrr + existing.LockerFeeIrr;
            return new SplitPaymentResult(
                true,
                true,
                existing.Id,
                existingGross,
                existing.DiscountAmountIrr,
                existing.TaxAmountIrr,
                existing.RoundingAdjustmentIrr,
                existing.NetTotalIrr,
                existing.PaidTotalIrr,
                existing.RemainingBalanceIrr,
                "تراکنش تکراری با کلید Idempotency شناسایی و بدون ثبت مجدد برگردانده شد.");
        }

        var gross = Math.Max(0, request.ShahriehIrr)
            + Math.Max(0, request.RegistrationFeeIrr)
            + Math.Max(0, request.InsuranceFeeIrr)
            + Math.Max(0, request.LockerFeeIrr);

        var percentDiscount = request.DiscountPercent > 0
            ? (long)Math.Round(gross * request.DiscountPercent / 100m, MidpointRounding.AwayFromZero)
            : 0L;
        var discountAmount = Math.Min(gross, Math.Max(0, percentDiscount + Math.Max(0, request.DiscountFixedIrr)));

        var taxable = Math.Max(0, gross - discountAmount);
        var taxAmount = request.TaxRatePercent > 0
            ? (long)Math.Round(taxable * request.TaxRatePercent / 100m, MidpointRounding.AwayFromZero)
            : 0L;

        var preRoundTotal = taxable + taxAmount;
        var netTotal = preRoundTotal;
        var roundingAdj = 0L;
        if (request.RoundingStepIrr > 0)
        {
            var step = request.RoundingStepIrr;
            netTotal = (long)Math.Round((decimal)preRoundTotal / step, MidpointRounding.AwayFromZero) * step;
            roundingAdj = netTotal - preRoundTotal;
        }

        var splits = request.Splits ?? Array.Empty<PaymentSplitInput>();
        foreach (var split in splits)
        {
            if (split.AmountIrr < 0)
            {
                throw new ArgumentException("مبلغ هر بخش پرداخت نمی‌تواند منفی باشد.");
            }
        }

        var paidTotal = splits.Sum(s => s.AmountIrr);
        var remainingBalance = Math.Max(0, netTotal - paidTotal);

        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
            : null;

        var cashRegisterId = request.CashRegisterId;
        if (!cashRegisterId.HasValue)
        {
            cashRegisterId = await db.CashRegisters
                .Where(c => c.IsOpen)
                .Select(c => (int?)c.Id)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);
        }

        var entry = new LedgerEntry
        {
            IdempotencyKey = key,
            EntryType = LedgerEntryType.Payment,
            CashRegisterId = cashRegisterId,
            MemberId = request.MemberId,
            SubscriptionId = request.SubscriptionId,
            IncomeCenterId = request.IncomeCenterId,
            ShahriehIrr = Math.Max(0, request.ShahriehIrr),
            RegistrationFeeIrr = Math.Max(0, request.RegistrationFeeIrr),
            InsuranceFeeIrr = Math.Max(0, request.InsuranceFeeIrr),
            LockerFeeIrr = Math.Max(0, request.LockerFeeIrr),
            DiscountPercent = Math.Max(0, request.DiscountPercent),
            DiscountAmountIrr = discountAmount,
            TaxRatePercent = Math.Max(0, request.TaxRatePercent),
            TaxAmountIrr = taxAmount,
            RoundingAdjustmentIrr = roundingAdj,
            NetTotalIrr = netTotal,
            PaidTotalIrr = paidTotal,
            RemainingBalanceIrr = remainingBalance,
            DebitIrr = netTotal,
            CreditIrr = paidTotal,
            Notes = request.Notes,
            RecordedBy = string.IsNullOrWhiteSpace(request.RecordedBy) ? "Reception" : request.RecordedBy.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };

        foreach (var s in splits.Where(x => x.AmountIrr > 0))
        {
            entry.Splits.Add(new PaymentSplit
            {
                Method = s.Method,
                AmountIrr = s.AmountIrr,
                ReferenceNumber = s.ReferenceNumber
            });

            // Mirror into legacy PaymentTransactions table so existing dashboard reports remain synchronized
            db.PaymentTransactions.Add(new PaymentTransaction
            {
                MemberId = request.MemberId,
                SubscriptionId = request.SubscriptionId,
                AmountIrr = s.AmountIrr,
                Method = s.Method,
                Category = PaymentCategory.MembershipFee,
                ReferenceNumber = s.ReferenceNumber,
                Description = string.IsNullOrWhiteSpace(request.Notes) ? "پرداخت ترکیبی (دفتر کل)" : request.Notes,
                PaidAtUtc = entry.CreatedAtUtc
            });
        }

        db.LedgerEntries.Add(entry);

        if (request.SubscriptionId.HasValue)
        {
            var sub = await db.MemberSubscriptions.FirstOrDefaultAsync(s => s.Id == request.SubscriptionId.Value, ct).ConfigureAwait(false);
            if (sub is not null)
            {
                sub.PaidAmountIrr += paidTotal;
            }
        }



        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        if (tx is not null) await tx.CommitAsync(ct).ConfigureAwait(false);

        return new SplitPaymentResult(
            true,
            false,
            entry.Id,
            gross,
            discountAmount,
            taxAmount,
            roundingAdj,
            netTotal,
            paidTotal,
            remainingBalance,
            "پرداخت با موفقیت در دفتر کل ثبت شد.");
    }

    public async Task<RefundResult> RefundSubscriptionAsync(RefundSubscriptionRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            throw new ArgumentException("کلید یکتای استرداد (IdempotencyKey) الزامی است.");
        }
        if (request.RefundAmountIrr <= 0)
        {
            throw new ArgumentException("مبلغ استرداد باید بیشتر از صفر باشد.");
        }

        var key = request.IdempotencyKey.Trim();
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        var existingRefund = await db.RefundRecords
            .AsNoTracking()
            .Include(r => r.Subscription)
            .FirstOrDefaultAsync(r => r.IdempotencyKey == key, ct)
            .ConfigureAwait(false);

        if (existingRefund is not null)
        {
            return new RefundResult(
                true,
                true,
                existingRefund.Id,
                existingRefund.OffsettingLedgerEntryId,
                existingRefund.RefundAmountIrr,
                existingRefund.Subscription?.Status ?? SubscriptionStatus.Refunded,
                "درخواست استرداد تکراری با کلید Idempotency برگردانده شد.");
        }

        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
            : null;

        var sub = await db.MemberSubscriptions
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("اشتراک مورد نظر برای استرداد یافت نشد.");

        var costCenterId = await db.CostCenters
            .Where(c => c.Code == "REFUND")
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        var cashRegisterId = await db.CashRegisters
            .Where(c => c.IsOpen)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        var nowUtc = DateTime.UtcNow;

        // Offsetting ledger entry (never deletes prior payment history)
        var offsetEntry = new LedgerEntry
        {
            IdempotencyKey = $"refund-ledger:{key}",
            EntryType = LedgerEntryType.Refund,
            CashRegisterId = cashRegisterId,
            MemberId = sub.MemberId,
            SubscriptionId = sub.Id,
            CostCenterId = costCenterId,
            NetTotalIrr = -request.RefundAmountIrr,
            PaidTotalIrr = -request.RefundAmountIrr,
            RemainingBalanceIrr = 0,
            DebitIrr = request.RefundAmountIrr,
            CreditIrr = 0,
            Notes = $"استرداد اشتراک #{sub.Id}: {request.Reason}",
            RecordedBy = string.IsNullOrWhiteSpace(request.ProcessedBy) ? "Manager" : request.ProcessedBy.Trim(),
            CreatedAtUtc = nowUtc
        };
        offsetEntry.Splits.Add(new PaymentSplit
        {
            Method = request.RefundMethod,
            AmountIrr = -request.RefundAmountIrr,
            ReferenceNumber = $"REFUND-{sub.Id}"
        });

        db.LedgerEntries.Add(offsetEntry);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        var refundRecord = new RefundRecord
        {
            IdempotencyKey = key,
            SubscriptionId = sub.Id,
            MemberId = sub.MemberId,
            OffsettingLedgerEntryId = offsetEntry.Id,
            RefundAmountIrr = request.RefundAmountIrr,
            RefundMethod = request.RefundMethod,
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? "انصراف عضو" : request.Reason.Trim(),
            ProcessedBy = offsetEntry.RecordedBy,
            RefundedAtUtc = nowUtc
        };
        db.RefundRecords.Add(refundRecord);

        // Mirror negative refund transaction in legacy table
        db.PaymentTransactions.Add(new PaymentTransaction
        {
            MemberId = sub.MemberId,
            SubscriptionId = sub.Id,
            AmountIrr = -request.RefundAmountIrr,
            Method = request.RefundMethod,
            Category = PaymentCategory.Refund,
            Description = offsetEntry.Notes,
            PaidAtUtc = nowUtc
        });

        if (request.DeactivateSubscription)
        {
            sub.Status = SubscriptionStatus.Refunded;
        }

        db.AuditLogs.Add(new AuditLog
        {
            Category = "Finance",
            Action = "SubscriptionRefund",
            Actor = offsetEntry.RecordedBy,
            Details = $"SubscriptionId={sub.Id}, AmountIrr={request.RefundAmountIrr}, Method={request.RefundMethod}, Reason={refundRecord.Reason}",
            CreatedAtUtc = nowUtc
        });

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        if (tx is not null) await tx.CommitAsync(ct).ConfigureAwait(false);

        return new RefundResult(
            true,
            false,
            refundRecord.Id,
            offsetEntry.Id,
            refundRecord.RefundAmountIrr,
            sub.Status,
            "استرداد با سند جبرانی ثبت و وضعیت اشتراک به‌روزرسانی شد.");
    }

    public async Task<DailyCloseReportDto> GetDailyCloseReportAsync(DateTime? targetDateUtc = null, CancellationToken ct = default)
    {
        var anchorUtc = targetDateUtc ?? DateTime.UtcNow;
        var tehranTz = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");
        var tehranDay = PersianDateHelper.ToTehranTime(anchorUtc).Date;
        var periodStartUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(tehranDay, DateTimeKind.Unspecified), tehranTz);
        var periodEndUtc = periodStartUtc.AddDays(1);

        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var entries = await db.LedgerEntries
            .AsNoTracking()
            .Include(e => e.Splits)
            .Where(e => e.CreatedAtUtc >= periodStartUtc && e.CreatedAtUtc < periodEndUtc)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var payments = entries.Where(e => e.EntryType == LedgerEntryType.Payment).ToList();
        var refunds = entries.Where(e => e.EntryType == LedgerEntryType.Refund).ToList();

        var grossReceipts = payments.Sum(p => p.PaidTotalIrr);
        var totalDiscounts = payments.Sum(p => p.DiscountAmountIrr);
        var totalTax = payments.Sum(p => p.TaxAmountIrr);
        var totalRefunds = refunds.Sum(r => Math.Abs(r.PaidTotalIrr));
        var netCashFlow = grossReceipts - totalRefunds;

        var breakdown = entries
            .SelectMany(e => e.Splits)
            .GroupBy(s => s.Method)
            .Select(g => new MethodBreakdownDto(
                g.Key,
                GetMethodLabel(g.Key),
                g.Sum(x => x.AmountIrr),
                g.Count()))
            .OrderByDescending(b => Math.Abs(b.TotalIrr))
            .ToList();

        return new DailyCloseReportDto(
            PersianDateHelper.ToPersianDate(periodStartUtc),
            periodStartUtc,
            periodEndUtc,
            grossReceipts,
            totalDiscounts,
            totalTax,
            totalRefunds,
            netCashFlow,
            payments.Count,
            refunds.Count,
            breakdown);
    }

    public async Task<IReadOnlyList<IncomeCenter>> GetIncomeCentersAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.IncomeCenters.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Id).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CostCenter>> GetCostCentersAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.CostCenters.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Id).ToListAsync(ct).ConfigureAwait(false);
    }

    private static string GetMethodLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "نقدی",
        PaymentMethod.CardPos => "کارت‌خوان (POS)",
        PaymentMethod.BankTransfer => "کارت‌به‌کارت / واریز",
        PaymentMethod.Credit => "نسیه / اعتباری",
        PaymentMethod.Wallet => "کیف پول",
        PaymentMethod.Contract => "قرارداد سازمانی",
        _ => method.ToString()
    };
}
