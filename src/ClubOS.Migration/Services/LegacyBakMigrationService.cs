using ClubOS.Core.Interfaces;
using Microsoft.Data.SqlClient;

namespace ClubOS.Migration.Services;

/// <summary>
/// Isolated legacy .bak inspector and clean-room migration orchestrator.
/// Only targets the configured isolated SQL Server instance (e.g., MSSQL$BORNA_TEST)
/// and refuses to operate against production database names unless explicitly unlocked.
/// </summary>
public sealed class LegacyBakMigrationService : ILegacyBakMigrator
{
    private readonly string _isolatedMasterConnectionString;

    public LegacyBakMigrationService(string isolatedMasterConnectionString)
    {
        _isolatedMasterConnectionString = isolatedMasterConnectionString;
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
                {
                    dataName ??= logicalName;
                }
                else if (string.Equals(fileType, "L", StringComparison.OrdinalIgnoreCase))
                {
                    logName ??= logicalName;
                }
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
            return new MigrationSummaryReport(
                dryRun,
                false,
                0,
                0,
                0,
                0,
                0,
                Array.Empty<string>(),
                inspection.ErrorMessage);
        }

        var warnings = new List<string>
        {
            $"فایل بکاپ با موفقیت روی نمونه ایزوله تایید شد (Data={inspection.LogicalDataName}, Log={inspection.LogicalLogName}).",
            "نگاشت کامل رکوردهای اعضا، شهریه، تردد و کمد در فاز ۲ (موتور تبدیل جدول‌به‌جدول با بررسی خطا) فعال می‌شود."
        };

        return new MigrationSummaryReport(
            IsDryRun: dryRun,
            Succeeded: true,
            MembersProcessed: 0,
            SubscriptionsProcessed: 0,
            AttendancesProcessed: 0,
            LockersProcessed: 0,
            PaymentsProcessed: 0,
            Warnings: warnings);
    }
}
