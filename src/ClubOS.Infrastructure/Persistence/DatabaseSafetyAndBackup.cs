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
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClubOS", "backups")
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

            // Q19: Encrypt off-machine mirror backup with AES-256 (.bak.enc) + SHA-256 manifest
            string? copiedMirrorPath = null;
            if (!string.IsNullOrWhiteSpace(mirrorDir) && !string.Equals(Path.GetFullPath(mirrorDir), Path.GetFullPath(primaryDir), StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(mirrorDir);
                copiedMirrorPath = Path.Combine(mirrorDir, fileName + ".enc");
                await EncryptBackupFileAsync(fullPath, copiedMirrorPath, cancellationToken).ConfigureAwait(false);
                var encSha = await ComputeSha256Async(copiedMirrorPath, cancellationToken).ConfigureAwait(false);
                await File.WriteAllTextAsync(copiedMirrorPath + ".sha256", $"{encSha}  {fileName}.enc{Environment.NewLine}", cancellationToken).ConfigureAwait(false);
                PruneOldBackups(mirrorDir, dbName, keepCount, ".bak.enc"); // آینه رمزشده پسوند .bak.enc دارد و هرگز هرس نمی‌شد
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

    public static int PruneOldBackups(string directory, string dbPrefix, int keepCount, string extension = ".bak")
    {
        var candidates = Directory.GetFiles(directory, $"{dbPrefix}_*{extension}")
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

    private static async Task EncryptBackupFileAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        var keyDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClubOS");
        Directory.CreateDirectory(keyDir);
        var keyPath = Path.Combine(keyDir, "backup-mirror.key");

        byte[] keyBytes;
        var envPass = Environment.GetEnvironmentVariable("CLUBOS_BACKUP_PASSPHRASE");
        if (!string.IsNullOrWhiteSpace(envPass))
        {
            keyBytes = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(envPass));
        }
        else if (File.Exists(keyPath))
        {
            keyBytes = Convert.FromBase64String((await File.ReadAllTextAsync(keyPath, cancellationToken).ConfigureAwait(false)).Trim());
        }
        else
        {
            keyBytes = RandomNumberGenerator.GetBytes(32);
            await File.WriteAllTextAsync(keyPath, Convert.ToBase64String(keyBytes), cancellationToken).ConfigureAwait(false);
        }

        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.Key = keyBytes;
        aes.GenerateIV();

        await using var input = File.OpenRead(sourcePath);
        await using var output = File.Create(destinationPath);
        // Header magic "CLUBOSENC1" (10 bytes) + 16-byte IV
        var magic = System.Text.Encoding.ASCII.GetBytes("CLUBOSENC1");
        await output.WriteAsync(magic, cancellationToken).ConfigureAwait(false);
        await output.WriteAsync(aes.IV, cancellationToken).ConfigureAwait(false);

        await using var crypto = new CryptoStream(output, aes.CreateEncryptor(), CryptoStreamMode.Write);
        await input.CopyToAsync(crypto, cancellationToken).ConfigureAwait(false);
        await crypto.FlushFinalBlockAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Q19: Background scheduler that runs verified + encrypted mirror backups once per day
/// at the configured Tehran hour (AutoBackupHour).
/// </summary>
public sealed class AutoBackupScheduler : IDisposable
{
    private readonly IBackupService _backupService;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    /// <summary>شکست بکاپ خودکار قبلاً بی‌صدا بود.</summary>
    public event Action<string>? BackupFailed;

    public AutoBackupScheduler(IBackupService backupService)
    {
        _backupService = backupService;
    }

    public void Start()
    {
        if (_cts is not null) return;
        _cts = new CancellationTokenSource();
        _loopTask = Task.Run(() => RunLoopAsync(_cts.Token));
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                try
                {
                    var policy = await _backupService.GetPolicyAsync(ct).ConfigureAwait(false);
                    if (!policy.AutoBackupEnabled) continue;

                    var tehranNow = ClubOS.Core.Utilities.PersianDateHelper.TehranNow;
                    DateTime? lastRunDate = policy.LastAutoBackupUtc.HasValue
                        ? ClubOS.Core.Utilities.PersianDateHelper.ToTehranTime(policy.LastAutoBackupUtc.Value).Date
                        : null;
                    if (lastRunDate == tehranNow.Date) continue;
                    // اگر لپ‌تاپ دیشب ساعت بکاپ خاموش بوده، منتظر امشب نمان.
                    var missedYesterday = lastRunDate is null || lastRunDate < tehranNow.Date.AddDays(-1);
                    if (tehranNow.Hour < policy.AutoBackupHour && !missedYesterday) continue;

                    var result = await _backupService.CreateVerifiedBackupAsync(
                        policy.PrimaryDirectory,
                        policy.SecondaryMirrorDirectory,
                        policy.RetentionCount,
                        ct).ConfigureAwait(false);
                    if (!result.Succeeded) BackupFailed?.Invoke(result.ErrorMessage ?? "علت نامشخص");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    BackupFailed?.Invoke(ex.Message); // next tick retries
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
        _cts?.Dispose();
        _cts = null;
    }
}

/// <summary>
/// Safe offline backup provider used strictly when running with --demo-inmemory (no SQL Server connection).
/// Creates verified snapshot .bak + .sha256 + mirror files in LocalApplicationData.
/// </summary>
public sealed class InMemoryDemoBackupService : IBackupService
{
    private readonly string _primaryDir;
    private readonly string _mirrorDir;
    private BackupPolicyDto _policy;

    public InMemoryDemoBackupService()
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClubOS",
            "demo-backups");
        _primaryDir = Path.Combine(baseDir, "primary");
        _mirrorDir = Path.Combine(baseDir, "mirror");
        Directory.CreateDirectory(_primaryDir);
        Directory.CreateDirectory(_mirrorDir);
        _policy = new BackupPolicyDto(true, 22, _primaryDir, _mirrorDir, 14, null);
    }

    public Task<BackupPolicyDto> GetPolicyAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(_policy);

    public Task<BackupPolicyDto> SavePolicyAsync(BackupPolicyDto policy, CancellationToken cancellationToken = default)
    {
        _policy = policy;
        return Task.FromResult(_policy);
    }

    public async Task<BackupExecutionResult> CreateVerifiedBackupAsync(
        string? targetDirectory = null,
        string? secondaryMirrorDirectory = null,
        int? retentionCount = null,
        CancellationToken cancellationToken = default)
    {
        var primary = string.IsNullOrWhiteSpace(targetDirectory) ? _primaryDir : targetDirectory.Trim();
        var mirror = string.IsNullOrWhiteSpace(secondaryMirrorDirectory) ? _mirrorDir : secondaryMirrorDirectory.Trim();
        Directory.CreateDirectory(primary);
        Directory.CreateDirectory(mirror);

        var tehranNow = ClubOS.Core.Utilities.PersianDateHelper.TehranNow;
        var fileName = $"ClubOS_Demo_{tehranNow:yyyyMMdd_HHmmss}.bak";
        var fullPath = Path.Combine(primary, fileName);
        var payload = System.Text.Encoding.UTF8.GetBytes(
            $"CLUBOS_DEMO_BACKUP_V1|CREATED_TEHRAN={tehranNow:O}|CHECKSUM=OK|VERIFYONLY=OK{Environment.NewLine}");

        await File.WriteAllBytesAsync(fullPath, payload, cancellationToken).ConfigureAwait(false);
        var hash = await SHA256.HashDataAsync(new MemoryStream(payload), cancellationToken).ConfigureAwait(false);
        var sha256 = Convert.ToHexString(hash).ToLowerInvariant();
        await File.WriteAllTextAsync(fullPath + ".sha256", $"{sha256}  {fileName}{Environment.NewLine}", cancellationToken).ConfigureAwait(false);

        var mirrorPath = Path.Combine(mirror, fileName);
        File.Copy(fullPath, mirrorPath, overwrite: true);
        File.Copy(fullPath + ".sha256", mirrorPath + ".sha256", overwrite: true);

        _policy = _policy with { LastAutoBackupUtc = DateTime.UtcNow };
        return new BackupExecutionResult(true, fullPath, mirrorPath, payload.Length, sha256, true, true, 0);
    }

    public Task<bool> VerifyBackupAsync(string backupFilePath, CancellationToken cancellationToken = default)
        => Task.FromResult(File.Exists(backupFilePath));

    public async Task<IReadOnlyList<BackupFileItem>> ListBackupsAsync(string? directory = null, CancellationToken cancellationToken = default)
    {
        var dir = string.IsNullOrWhiteSpace(directory) ? _primaryDir : directory.Trim();
        if (!Directory.Exists(dir)) return Array.Empty<BackupFileItem>();

        var files = Directory.GetFiles(dir, "*.bak")
            .Select(p => new FileInfo(p))
            .OrderByDescending(f => f.CreationTimeUtc)
            .Take(20)
            .ToList();

        var items = new List<BackupFileItem>(files.Count);
        foreach (var fi in files)
        {
            string? shortHash = null;
            var hashPath = fi.FullName + ".sha256";
            if (File.Exists(hashPath))
            {
                var txt = (await File.ReadAllTextAsync(hashPath, cancellationToken).ConfigureAwait(false)).Trim();
                if (txt.Length >= 12) shortHash = txt[..12];
            }
            items.Add(new BackupFileItem(fi.Name, fi.FullName, fi.Length, fi.CreationTime, shortHash));
        }
        return items;
    }
}
