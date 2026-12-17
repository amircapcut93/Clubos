using System.Security.Cryptography;
using ClubOS.Core.Entities;
using ClubOS.Core.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Infrastructure.Persistence;

public sealed class DatabaseSafetyOptions
{
    public bool AllowProductionInstance { get; set; } = false;
    public string ExpectedIsolatedInstance { get; set; } = "BORNA_TEST";
}

public static class DatabaseSafetyGuard
{
    public static async Task VerifyTargetInstanceAsync(
        string connectionString,
        DatabaseSafetyOptions options,
        CancellationToken cancellationToken = default)
    {
        if (options.AllowProductionInstance)
        {
            return;
        }

        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = "master"
        };

        await using var conn = new SqlConnection(builder.ConnectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT CAST(SERVERPROPERTY('InstanceName') AS nvarchar(128))";
        var instanceName = (await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))?.ToString() ?? string.Empty;

        if (!string.Equals(instanceName, options.ExpectedIsolatedInstance, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"محافظ ایمنی فعال است: اتصال به نمونه '{instanceName}' مسدود شد. در حالت توسعه فقط نمونه ایزوله '{options.ExpectedIsolatedInstance}' مجاز است.");
        }
    }
}

public sealed class SqlBackupService : IBackupService
{
    private readonly string _connectionString;
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;
    private readonly DatabaseSafetyOptions _safetyOptions;

    public SqlBackupService(
        string connectionString,
        IDbContextFactory<ClubOsDbContext> dbFactory,
        DatabaseSafetyOptions? safetyOptions = null)
    {
        _connectionString = connectionString;
        _dbFactory = dbFactory;
        _safetyOptions = safetyOptions ?? new DatabaseSafetyOptions();
    }

    public async Task<BackupPolicyDto> GetPolicyAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var entity = await db.BackupPolicySettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (entity is null)
        {
            entity = new BackupPolicySettings();
            db.BackupPolicySettings.Add(entity);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new BackupPolicyDto(
            entity.AutoBackupEnabled,
            entity.AutoBackupHour,
            entity.PrimaryDirectory,
            entity.SecondaryMirrorDirectory,
            entity.RetentionCount,
            entity.LastAutoBackupUtc);
    }

    public async Task<BackupPolicyDto> SavePolicyAsync(BackupPolicyDto policy, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var entity = await db.BackupPolicySettings.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (entity is null)
        {
            entity = new BackupPolicySettings();
            db.BackupPolicySettings.Add(entity);
        }

        entity.AutoBackupEnabled = policy.AutoBackupEnabled;
        entity.AutoBackupHour = Math.Clamp(policy.AutoBackupHour, 0, 23);
        entity.PrimaryDirectory = string.IsNullOrWhiteSpace(policy.PrimaryDirectory)
            ? @"C:\Users\alpha\OpenBot\Shared\ClubOS\backups"
            : policy.PrimaryDirectory.Trim();
        entity.SecondaryMirrorDirectory = string.IsNullOrWhiteSpace(policy.SecondaryMirrorDirectory)
            ? null
            : policy.SecondaryMirrorDirectory.Trim();
        entity.RetentionCount = Math.Clamp(policy.RetentionCount, 1, 180);
        entity.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new BackupPolicyDto(
            entity.AutoBackupEnabled,
            entity.AutoBackupHour,
            entity.PrimaryDirectory,
            entity.SecondaryMirrorDirectory,
            entity.RetentionCount,
            entity.LastAutoBackupUtc);
    }

    public async Task<BackupExecutionResult> CreateVerifiedBackupAsync(
        string? targetDirectory = null,
        string? secondaryMirrorDirectory = null,
        int? retentionCount = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await DatabaseSafetyGuard.VerifyTargetInstanceAsync(_connectionString, _safetyOptions, cancellationToken).ConfigureAwait(false);

            var policy = await GetPolicyAsync(cancellationToken).ConfigureAwait(false);
            var primaryDir = string.IsNullOrWhiteSpace(targetDirectory) ? policy.PrimaryDirectory : targetDirectory.Trim();
            var mirrorDir = secondaryMirrorDirectory ?? policy.SecondaryMirrorDirectory;
            var keepCount = Math.Clamp(retentionCount ?? policy.RetentionCount, 1, 180);

            Directory.CreateDirectory(primaryDir);

            var builder = new SqlConnectionStringBuilder(_connectionString);
            var dbName = builder.InitialCatalog;
            if (string.IsNullOrWhiteSpace(dbName) || string.Equals(dbName, "club", StringComparison.OrdinalIgnoreCase))
            {
                return new BackupExecutionResult(false, null, null, 0, null, false, false, 0, "نام دیتابیس هدف برای بکاپ نامعتبر یا محافظت‌شده است.");
            }

            var tehranNow = ClubOS.Core.Utilities.PersianDateHelper.TehranNow;
            var fileName = $"{dbName}_{tehranNow:yyyyMMdd_HHmmss}.bak";
            var fullPath = Path.Combine(primaryDir, fileName);

            var masterBuilder = new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = "master" };
            await using var conn = new SqlConnection(masterBuilder.ConnectionString);
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            // SQL Server Express supports CHECKSUM and INIT; COMPRESSION is attempted with clean fallback if Express edition disallows it.
            try
            {
                await ExecuteBackupSqlAsync(conn, dbName, fullPath, useCompression: true, cancellationToken).ConfigureAwait(false);
            }
            catch (SqlException ex) when (ex.Number == 1844)
            {
                await ExecuteBackupSqlAsync(conn, dbName, fullPath, useCompression: false, cancellationToken).ConfigureAwait(false);
            }

            var verified = await VerifyBackupAsync(fullPath, cancellationToken).ConfigureAwait(false);
            if (!verified)
            {
                return new BackupExecutionResult(false, fullPath, null, 0, null, true, false, 0, "تایید سلامت بکاپ (RESTORE VERIFYONLY) ناموفق بود.");
            }

            var fileSize = new FileInfo(fullPath).Length;
            var sha256 = await ComputeSha256Async(fullPath, cancellationToken).ConfigureAwait(false);
            var hashFile = fullPath + ".sha256";
            await File.WriteAllTextAsync(hashFile, $"{sha256}  {fileName}{Environment.NewLine}", cancellationToken).ConfigureAwait(false);

            string? copiedMirrorPath = null;
            if (!string.IsNullOrWhiteSpace(mirrorDir) && !string.Equals(Path.GetFullPath(mirrorDir), Path.GetFullPath(primaryDir), StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(mirrorDir);
                copiedMirrorPath = Path.Combine(mirrorDir, fileName);
                File.Copy(fullPath, copiedMirrorPath, overwrite: true);
                File.Copy(hashFile, copiedMirrorPath + ".sha256", overwrite: true);
                PruneOldBackups(mirrorDir, dbName, keepCount);
            }

            var pruned = PruneOldBackups(primaryDir, dbName, keepCount);

            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var settingsRow = await db.BackupPolicySettings.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (settingsRow is not null)
            {
                settingsRow.LastAutoBackupUtc = DateTime.UtcNow;
            }

            db.AuditLogs.Add(new AuditLog
            {
                Category = "Backup",
                Action = "VerifiedBackupCreated",
                Details = $"بکاپ تاییدشده ساخته شد: {fileName} ({fileSize / 1024.0:0.#} KB) | SHA256={sha256[..12]} | کپی دوم={(copiedMirrorPath is not null ? "بله" : "خیر")}"
            });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return new BackupExecutionResult(true, fullPath, copiedMirrorPath, fileSize, sha256, true, true, pruned);
        }
        catch (Exception ex)
        {
            return new BackupExecutionResult(false, null, null, 0, null, false, false, 0, ex.Message);
        }
    }

    public async Task<bool> VerifyBackupAsync(string backupFilePath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(backupFilePath))
        {
            return false;
        }

        await DatabaseSafetyGuard.VerifyTargetInstanceAsync(_connectionString, _safetyOptions, cancellationToken).ConfigureAwait(false);

        var masterBuilder = new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = "master" };
        await using var conn = new SqlConnection(masterBuilder.ConnectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 180;
        cmd.CommandText = "RESTORE VERIFYONLY FROM DISK = @Path WITH CHECKSUM";
        cmd.Parameters.AddWithValue("@Path", backupFilePath);
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<IReadOnlyList<BackupFileItem>> ListBackupsAsync(
        string? directory = null,
        CancellationToken cancellationToken = default)
    {
        var policy = await GetPolicyAsync(cancellationToken).ConfigureAwait(false);
        var dir = string.IsNullOrWhiteSpace(directory) ? policy.PrimaryDirectory : directory.Trim();
        if (!Directory.Exists(dir))
        {
            return Array.Empty<BackupFileItem>();
        }

        var files = Directory.GetFiles(dir, "*.bak")
            .Select(path => new FileInfo(path))
            .OrderByDescending(f => f.CreationTimeUtc)
            .Take(50)
            .ToList();

        var result = new List<BackupFileItem>(files.Count);
        foreach (var fi in files)
        {
            string? shortHash = null;
            var hashFile = fi.FullName + ".sha256";
            if (File.Exists(hashFile))
            {
                var text = (await File.ReadAllTextAsync(hashFile, cancellationToken).ConfigureAwait(false)).Trim();
                if (text.Length >= 12)
                {
                    shortHash = text[..12];
                }
            }

            result.Add(new BackupFileItem(fi.Name, fi.FullName, fi.Length, fi.CreationTime, shortHash));
        }

        return result;
    }

    private static async Task ExecuteBackupSqlAsync(
        SqlConnection conn,
        string dbName,
        string fullPath,
        bool useCompression,
        CancellationToken cancellationToken)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 180;
        var compressionClause = useCompression ? "COMPRESSION, " : "";
        cmd.CommandText = $"BACKUP DATABASE [{dbName}] TO DISK = @Path WITH {compressionClause}CHECKSUM, INIT, STATS = 25";
        cmd.Parameters.AddWithValue("@Path", fullPath);
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static int PruneOldBackups(string directory, string dbPrefix, int keepCount)
    {
        var candidates = Directory.GetFiles(directory, $"{dbPrefix}_*.bak")
            .Select(p => new FileInfo(p))
            .OrderByDescending(f => f.CreationTimeUtc)
            .Skip(keepCount)
            .ToList();

        var pruned = 0;
        foreach (var old in candidates)
        {
            try
            {
                old.Delete();
                var hashPath = old.FullName + ".sha256";
                if (File.Exists(hashPath)) File.Delete(hashPath);
                pruned++;
            }
            catch
            {
                // Ignore locked old backup files.
            }
        }

        return pruned;
    }
}
