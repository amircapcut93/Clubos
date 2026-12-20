using System.Data;
using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace ClubOS.Infrastructure.Persistence;

public sealed record BornaLiveProbeResultDto(
    bool Ok,
    bool ReadOnlyEnforced,
    bool BlockedByGuard,
    string TargetLabel,
    string InstanceName,
    string DatabaseName,
    int? TotalMembersCount,
    int? ActiveMembersCount,
    int? FingerprintMembersCount,
    int? DevicesCount,
    long ElapsedMs,
    DateTime CheckedAtUtc,
    string Message);

/// <summary>
/// Strictly read-only connectivity probe for the live Borna SQL Server database (default: .\SQLEXPRESS2022 / club).
/// Never writes, inserts, updates, deletes, or runs DDL.
/// Always forces ApplicationIntent=ReadOnly, READ UNCOMMITTED, BEGIN TRAN, and unconditional ROLLBACK.
/// Requires explicit user confirmation (confirmLiveTest == true) and never exposes credentials.
/// </summary>
public sealed class BornaLiveReadOnlyProbe
{
    public const string DefaultBornaConnectionString =
        "Server=.\\SQLEXPRESS2022;Database=club;Trusted_Connection=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly;Connect Timeout=5;Application Name=ClubOS_LiveReadOnlyProbe;";

    private readonly string? _configuredConnectionString;
    private readonly object _gate = new();
    private BornaLiveProbeResultDto? _lastResult;

    public BornaLiveReadOnlyProbe(string? configuredConnectionString = null)
    {
        _configuredConnectionString = string.IsNullOrWhiteSpace(configuredConnectionString)
            ? null
            : configuredConnectionString.Trim();
    }

    public bool IsConfiguredInSettings => _configuredConnectionString is not null;

    public string ConfiguredTargetLabel => SanitizeTargetLabel(GetEffectiveConnectionString(null));

    public BornaLiveProbeResultDto? LastResult
    {
        get
        {
            lock (_gate) return _lastResult;
        }
    }

    public void ClearLastResult()
    {
        lock (_gate) _lastResult = null;
    }

    public string GetEffectiveConnectionString(string? overrideConnectionString)
    {
        if (!string.IsNullOrWhiteSpace(overrideConnectionString))
        {
            return overrideConnectionString.Trim();
        }

        return _configuredConnectionString ?? DefaultBornaConnectionString;
    }

    public static string BuildReadOnlyConnectionString(string rawConnectionString)
    {
        var raw = new SqlConnectionStringBuilder(rawConnectionString);
        var builder = new SqlConnectionStringBuilder(rawConnectionString)
        {
            ApplicationIntent = ApplicationIntent.ReadOnly,
            TrustServerCertificate = true,
            ConnectTimeout = Math.Clamp(raw.ConnectTimeout, 2, 5),
            ApplicationName = "ClubOS_LiveReadOnlyProbe",
            Pooling = false
        };

        return builder.ConnectionString;
    }

    public static string SanitizeTargetLabel(string rawConnectionString)
    {
        try
        {
            var b = new SqlConnectionStringBuilder(rawConnectionString);
            var server = string.IsNullOrWhiteSpace(b.DataSource) ? "(پیش‌فرض)" : b.DataSource.Trim();
            var db = string.IsNullOrWhiteSpace(b.InitialCatalog) ? "(نامشخص)" : b.InitialCatalog.Trim();
            return $"{server} / {db}";
        }
        catch
        {
            return "(آدرس نامعتبر)";
        }
    }

    public async Task<BornaLiveProbeResultDto> ProbeAsync(
        bool confirmLiveTest,
        string? overrideConnectionString = null,
        CancellationToken ct = default)
    {
        var rawConn = GetEffectiveConnectionString(overrideConnectionString);
        var label = SanitizeTargetLabel(rawConn);

        if (!confirmLiveTest)
        {
            return new BornaLiveProbeResultDto(
                Ok: false,
                ReadOnlyEnforced: true,
                BlockedByGuard: true,
                TargetLabel: label,
                InstanceName: string.Empty,
                DatabaseName: string.Empty,
                TotalMembersCount: null,
                ActiveMembersCount: null,
                FingerprintMembersCount: null,
                DevicesCount: null,
                ElapsedMs: 0,
                CheckedAtUtc: DateTime.UtcNow,
                Message: "برای اتصال آزمایشی فقط‌خواندنی به دیتابیس زنده برنا، تأیید صریح کاربر (confirmLiveTest=true) لازم است.");
        }

        string safeConnStr;
        try
        {
            safeConnStr = BuildReadOnlyConnectionString(rawConn);
        }
        catch (Exception ex)
        {
            return StoreResult(new BornaLiveProbeResultDto(
                Ok: false,
                ReadOnlyEnforced: true,
                BlockedByGuard: false,
                TargetLabel: label,
                InstanceName: string.Empty,
                DatabaseName: string.Empty,
                TotalMembersCount: null,
                ActiveMembersCount: null,
                FingerprintMembersCount: null,
                DevicesCount: null,
                ElapsedMs: 0,
                CheckedAtUtc: DateTime.UtcNow,
                Message: $"رشته اتصال دیتابیس برنا معتبر نیست: {ex.Message}"));
        }

        var sw = Stopwatch.StartNew();
        try
        {
            await using var conn = new SqlConnection(safeConnStr);
            await conn.OpenAsync(ct).ConfigureAwait(false);

            await using var tran = (SqlTransaction)await conn.BeginTransactionAsync(
                IsolationLevel.ReadUncommitted,
                ct).ConfigureAwait(false);

            try
            {
                string instanceName = string.Empty;
                string dbName = string.Empty;
                await using (var metaCmd = conn.CreateCommand())
                {
                    metaCmd.Transaction = tran;
                    metaCmd.CommandTimeout = 5;
                    metaCmd.CommandText = "SELECT ISNULL(CAST(SERVERPROPERTY('InstanceName') AS nvarchar(128)), N''), ISNULL(DB_NAME(), N'')";
                    await using var reader = await metaCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                    if (await reader.ReadAsync(ct).ConfigureAwait(false))
                    {
                        instanceName = reader.GetString(0);
                        dbName = reader.GetString(1);
                    }
                }

                int? totalMembers = null;
                int? activeMembers = null;
                int? fpMembers = null;
                int? devicesCount = null;

                if (await TableExistsAsync(conn, tran, "tbl_Members", ct).ConfigureAwait(false))
                {
                    totalMembers = await ExecuteScalarIntAsync(conn, tran, "SELECT COUNT(*) FROM dbo.tbl_Members", ct).ConfigureAwait(false);

                    // Live Borna (legacy club) uses [Active]; ClubOS/isolated copies may use [IsActive].
                    // Only hard-coded column names are ever interpolated into the COUNT below.
                    string? activeColumn = null;
                    if (await ColumnExistsAsync(conn, tran, "tbl_Members", "Active", ct).ConfigureAwait(false))
                    {
                        activeColumn = "Active";
                    }
                    else if (await ColumnExistsAsync(conn, tran, "tbl_Members", "IsActive", ct).ConfigureAwait(false))
                    {
                        activeColumn = "IsActive";
                    }

                    if (activeColumn is not null)
                    {
                        activeMembers = await ExecuteScalarIntAsync(
                            conn,
                            tran,
                            $"SELECT COUNT(*) FROM dbo.tbl_Members WHERE [{activeColumn}] = 1",
                            ct).ConfigureAwait(false);
                    }

                    if (await ColumnExistsAsync(conn, tran, "tbl_Members", "FingerPrintFeature", ct).ConfigureAwait(false) &&
                        await ColumnExistsAsync(conn, tran, "tbl_Members", "FingerPrintID", ct).ConfigureAwait(false))
                    {
                        fpMembers = await ExecuteScalarIntAsync(
                            conn,
                            tran,
                            "SELECT COUNT(*) FROM dbo.tbl_Members WHERE FingerPrintFeature IS NOT NULL AND DATALENGTH(FingerPrintFeature) > 0 AND FingerPrintID > 0",
                            ct).ConfigureAwait(false);
                    }
                }

                if (await TableExistsAsync(conn, tran, "tbl_Devices", ct).ConfigureAwait(false))
                {
                    devicesCount = await ExecuteScalarIntAsync(conn, tran, "SELECT COUNT(*) FROM dbo.tbl_Devices", ct).ConfigureAwait(false);
                }

                sw.Stop();
                var summary = totalMembers.HasValue
                    ? $"اتصال فقط‌خواندنی برقرار شد: {totalMembers} عضو ({activeMembers?.ToString() ?? "-"} فعال) • {fpMembers?.ToString() ?? "-"} اثرانگشت • {devicesCount?.ToString() ?? "-"} دستگاه (بدون هیچ نوشتنی / Rollback انجام شد)."
                    : $"اتصال فقط‌خواندنی به {dbName} برقرار شد (بدون هیچ نوشتنی / Rollback انجام شد).";

                return StoreResult(new BornaLiveProbeResultDto(
                    Ok: true,
                    ReadOnlyEnforced: true,
                    BlockedByGuard: false,
                    TargetLabel: label,
                    InstanceName: instanceName,
                    DatabaseName: dbName,
                    TotalMembersCount: totalMembers,
                    ActiveMembersCount: activeMembers,
                    FingerprintMembersCount: fpMembers,
                    DevicesCount: devicesCount,
                    ElapsedMs: sw.ElapsedMilliseconds,
                    CheckedAtUtc: DateTime.UtcNow,
                    Message: summary));
            }
            finally
            {
                try
                {
                    await tran.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch
                {
                    // Ignore rollback errors if connection already dropped.
                }
            }
        }
        catch (Exception ex)
        {
            sw.Stop();
            return StoreResult(new BornaLiveProbeResultDto(
                Ok: false,
                ReadOnlyEnforced: true,
                BlockedByGuard: false,
                TargetLabel: label,
                InstanceName: string.Empty,
                DatabaseName: string.Empty,
                TotalMembersCount: null,
                ActiveMembersCount: null,
                FingerprintMembersCount: null,
                DevicesCount: null,
                ElapsedMs: sw.ElapsedMilliseconds,
                CheckedAtUtc: DateTime.UtcNow,
                Message: $"خطا در اتصال فقط‌خواندنی به دیتابیس زنده برنا ({label}): {ex.Message}"));
        }
    }

    private BornaLiveProbeResultDto StoreResult(BornaLiveProbeResultDto res)
    {
        lock (_gate) _lastResult = res;
        return res;
    }

    private static async Task<bool> TableExistsAsync(SqlConnection conn, SqlTransaction tran, string tableName, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tran;
        cmd.CommandTimeout = 5;
        cmd.CommandText = "SELECT CASE WHEN EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = @Table) THEN 1 ELSE 0 END";
        cmd.Parameters.AddWithValue("@Table", tableName);
        var val = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return Convert.ToInt32(val) == 1;
    }

    private static async Task<bool> ColumnExistsAsync(SqlConnection conn, SqlTransaction tran, string tableName, string columnName, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tran;
        cmd.CommandTimeout = 5;
        cmd.CommandText = "SELECT CASE WHEN EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = @Table AND COLUMN_NAME = @Col) THEN 1 ELSE 0 END";
        cmd.Parameters.AddWithValue("@Table", tableName);
        cmd.Parameters.AddWithValue("@Col", columnName);
        var val = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return Convert.ToInt32(val) == 1;
    }

    private static async Task<int> ExecuteScalarIntAsync(SqlConnection conn, SqlTransaction tran, string sql, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tran;
        cmd.CommandTimeout = 5;
        cmd.CommandText = sql;
        var val = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return val is null || val is DBNull ? 0 : Convert.ToInt32(val);
    }
}
