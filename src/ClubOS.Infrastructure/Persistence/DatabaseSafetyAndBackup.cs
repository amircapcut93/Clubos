using ClubOS.Core.Interfaces;
using Microsoft.Data.SqlClient;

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
    private readonly DatabaseSafetyOptions _safetyOptions;

    public SqlBackupService(string connectionString, DatabaseSafetyOptions? safetyOptions = null)
    {
        _connectionString = connectionString;
        _safetyOptions = safetyOptions ?? new DatabaseSafetyOptions();
    }

    public async Task<BackupExecutionResult> CreateVerifiedBackupAsync(
        string targetDirectory,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await DatabaseSafetyGuard.VerifyTargetInstanceAsync(_connectionString, _safetyOptions, cancellationToken).ConfigureAwait(false);

            Directory.CreateDirectory(targetDirectory);
            var builder = new SqlConnectionStringBuilder(_connectionString);
            var dbName = builder.InitialCatalog;
            if (string.IsNullOrWhiteSpace(dbName) || string.Equals(dbName, "club", StringComparison.OrdinalIgnoreCase))
            {
                return new BackupExecutionResult(false, null, 0, false, false, "نام دیتابیس هدف برای بکاپ نامعتبر یا محافظت‌شده است.");
            }

            var fileName = $"{dbName}_{DateTime.Now:yyyyMMdd_HHmmss}.bak";
            var fullPath = Path.Combine(targetDirectory, fileName);

            var masterBuilder = new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = "master" };
            await using var conn = new SqlConnection(masterBuilder.ConnectionString);
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandTimeout = 180;
                cmd.CommandText = $"BACKUP DATABASE [{dbName}] TO DISK = @Path WITH COMPRESSION, CHECKSUM, INIT, STATS = 25";
                cmd.Parameters.AddWithValue("@Path", fullPath);
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            var verified = await VerifyBackupAsync(fullPath, cancellationToken).ConfigureAwait(false);
            var fileSize = File.Exists(fullPath) ? new FileInfo(fullPath).Length : 0L;

            return new BackupExecutionResult(verified, fullPath, fileSize, true, verified, verified ? null : "تایید سلامت بکاپ (RESTORE VERIFYONLY) ناموفق بود.");
        }
        catch (Exception ex)
        {
            return new BackupExecutionResult(false, null, 0, false, false, ex.Message);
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
}
