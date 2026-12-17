using System.IO;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ClubOS.Desktop.Services;

public sealed record UpdateCheckResult(
    bool Ok,
    bool HasUpdate,
    string RepoUrl,
    string Branch,
    string CurrentSha,
    string CurrentShort,
    string LatestSha,
    string LatestShort,
    string LatestMessage,
    string LatestDate,
    bool IsGitRepo,
    bool CanAutoApply,
    string Message,
    int AheadBy = 0);

public sealed record UpdateApplyResult(
    bool Ok,
    bool Updated,
    bool NeedsReload,
    bool NeedsRestart,
    string FromSha,
    string ToSha,
    string Message,
    string Details);

public sealed class GitHubUpdateService
{
    public const string DefaultOwner = "amircapcut93";
    public const string DefaultRepo = "Clubos";
    public const string DefaultBranch = "main";
    public static readonly string DefaultRepoUrl = $"https://github.com/{DefaultOwner}/{DefaultRepo}";

    private static readonly HttpClient Http = CreateHttpClient();

    private readonly string? _repoRoot;
    private readonly string _stateFilePath;

    public GitHubUpdateService()
    {
        _repoRoot = FindRepoRoot();
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dir = Path.Combine(appData, "ClubOS");
        Directory.CreateDirectory(dir);
        _stateFilePath = Path.Combine(dir, "update-state.json");
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ClubOS-Desktop-Updater", "3.1"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        var isGitRepo = !string.IsNullOrEmpty(_repoRoot);
        var currentSha = await GetCurrentShaAsync(ct).ConfigureAwait(false);
        var currentShort = ShortSha(currentSha);

        try
        {
            var apiUrl = $"https://api.github.com/repos/{DefaultOwner}/{DefaultRepo}/commits/{DefaultBranch}";
            using var req = new HttpRequestMessage(HttpMethod.Get, apiUrl);
            ApplyOptionalAuth(req);

            using var res = await Http.SendAsync(req, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    Ok: false,
                    HasUpdate: false,
                    RepoUrl: DefaultRepoUrl,
                    Branch: DefaultBranch,
                    CurrentSha: currentSha,
                    CurrentShort: currentShort,
                    LatestSha: string.Empty,
                    LatestShort: "—",
                    LatestMessage: string.Empty,
                    LatestDate: string.Empty,
                    IsGitRepo: isGitRepo,
                    CanAutoApply: isGitRepo,
                    Message: $"اتصال به گیت‌هاب برقرار نشد (HTTP {(int)res.StatusCode}).");
            }

            await using var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;

            var latestSha = root.TryGetProperty("sha", out var shaEl) ? shaEl.GetString() ?? string.Empty : string.Empty;
            var latestShort = ShortSha(latestSha);
            var latestMsg = string.Empty;
            var latestDate = string.Empty;

            if (root.TryGetProperty("commit", out var commitEl))
            {
                if (commitEl.TryGetProperty("message", out var msgEl))
                {
                    var rawMsg = msgEl.GetString() ?? string.Empty;
                    latestMsg = rawMsg.Split('\n', 2)[0].Trim();
                }

                if (commitEl.TryGetProperty("author", out var authEl) &&
                    authEl.TryGetProperty("date", out var dateEl))
                {
                    latestDate = dateEl.GetString() ?? string.Empty;
                }
            }

            var hasUpdate = !string.IsNullOrEmpty(latestSha) &&
                            (string.IsNullOrEmpty(currentSha) ||
                             !string.Equals(currentSha, latestSha, StringComparison.OrdinalIgnoreCase));

            var aheadBy = 0;
            if (hasUpdate && !string.IsNullOrEmpty(currentSha))
            {
                aheadBy = await TryGetAheadCountAsync(currentSha, latestSha, ct).ConfigureAwait(false);
            }

            var message = hasUpdate
                ? (aheadBy > 0
                    ? $"نسخه جدید آماده است ({aheadBy} تغییر جدید روی گیت‌هاب)."
                    : "یک نسخه جدید روی مخزن گیت‌هاب موجود است.")
                : "برنامه کاملاً به‌روز است.";

            return new UpdateCheckResult(
                Ok: true,
                HasUpdate: hasUpdate,
                RepoUrl: DefaultRepoUrl,
                Branch: DefaultBranch,
                CurrentSha: currentSha,
                CurrentShort: currentShort,
                LatestSha: latestSha,
                LatestShort: latestShort,
                LatestMessage: latestMsg,
                LatestDate: latestDate,
                IsGitRepo: isGitRepo,
                CanAutoApply: isGitRepo,
                Message: message,
                AheadBy: aheadBy);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new UpdateCheckResult(
                Ok: false,
                HasUpdate: false,
                RepoUrl: DefaultRepoUrl,
                Branch: DefaultBranch,
                CurrentSha: currentSha,
                CurrentShort: currentShort,
                LatestSha: string.Empty,
                LatestShort: "—",
                LatestMessage: string.Empty,
                LatestDate: string.Empty,
                IsGitRepo: isGitRepo,
                CanAutoApply: isGitRepo,
                Message: "اتصال اینترنت یا دسترسی به GitHub برقرار نیست؛ برنامه در حالت آفلاین بدون مشکل کار می‌کند.");
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                Ok: false,
                HasUpdate: false,
                RepoUrl: DefaultRepoUrl,
                Branch: DefaultBranch,
                CurrentSha: currentSha,
                CurrentShort: currentShort,
                LatestSha: string.Empty,
                LatestShort: "—",
                LatestMessage: string.Empty,
                LatestDate: string.Empty,
                IsGitRepo: isGitRepo,
                CanAutoApply: isGitRepo,
                Message: $"خطا در بررسی بروزرسانی: {ex.Message}");
        }
    }

    public async Task<UpdateApplyResult> ApplyUpdateAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(_repoRoot))
        {
            return new UpdateApplyResult(
                Ok: false,
                Updated: false,
                NeedsReload: false,
                NeedsRestart: false,
                FromSha: string.Empty,
                ToSha: string.Empty,
                Message: "پوشه مخزن گیت (.git) در مسیر برنامه پیدا نشد؛ برنامه را از داخل پوشه کلون‌شده اجرا کنید.",
                Details: string.Empty);
        }

        var beforeSha = await GetCurrentShaAsync(ct).ConfigureAwait(false);

        var dirtyCheck = await RunGitAsync(_repoRoot, "status --porcelain --untracked-files=no", ct).ConfigureAwait(false);
        if (dirtyCheck.Ok && !string.IsNullOrWhiteSpace(dirtyCheck.Output))
        {
            return new UpdateApplyResult(
                Ok: false,
                Updated: false,
                NeedsReload: false,
                NeedsRestart: false,
                FromSha: ShortSha(beforeSha),
                ToSha: ShortSha(beforeSha),
                Message: "تغییرات محلی کامیت‌نشده در مخزن وجود دارد؛ ابتدا تغییرات را کامیت یا stash کنید.",
                Details: dirtyCheck.Output);
        }

        var fetch = await RunGitAsync(_repoRoot, $"fetch origin {DefaultBranch}", ct).ConfigureAwait(false);
        if (!fetch.Ok)
        {
            return new UpdateApplyResult(
                Ok: false,
                Updated: false,
                NeedsReload: false,
                NeedsRestart: false,
                FromSha: ShortSha(beforeSha),
                ToSha: ShortSha(beforeSha),
                Message: "دریافت اطلاعات از گیت‌هاب ناموفق بود.",
                Details: fetch.Output);
        }

        var pull = await RunGitAsync(_repoRoot, $"pull --ff-only origin {DefaultBranch}", ct).ConfigureAwait(false);
        if (!pull.Ok)
        {
            return new UpdateApplyResult(
                Ok: false,
                Updated: false,
                NeedsReload: false,
                NeedsRestart: false,
                FromSha: ShortSha(beforeSha),
                ToSha: ShortSha(beforeSha),
                Message: "بروزرسانی خودکار انجام نشد (احتمالاً تغییرات محلی ذخیره‌نشده دارید).",
                Details: pull.Output);
        }

        var afterSha = await GetCurrentShaAsync(ct).ConfigureAwait(false);
        if (string.Equals(beforeSha, afterSha, StringComparison.OrdinalIgnoreCase))
        {
            return new UpdateApplyResult(
                Ok: true,
                Updated: false,
                NeedsReload: false,
                NeedsRestart: false,
                FromSha: ShortSha(beforeSha),
                ToSha: ShortSha(afterSha),
                Message: "برنامه از قبل روی آخرین نسخه است.",
                Details: pull.Output);
        }

        var diff = await RunGitAsync(_repoRoot, $"diff --name-only {beforeSha} {afterSha}", ct).ConfigureAwait(false);
        var changedFiles = diff.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var uiChanged = changedFiles.Any(f =>
            f.Contains("wwwroot-react", StringComparison.OrdinalIgnoreCase) ||
            f.Contains("ClubOS.WebUI", StringComparison.OrdinalIgnoreCase));
        var desktopCodeChanged = changedFiles.Any(f =>
            f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
            f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ||
            f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase));

        if (uiChanged)
        {
            TrySyncWwwrootToBaseDir(_repoRoot);
        }

        SaveLastState(afterSha);

        var summary = desktopCodeChanged
            ? "بروزرسانی دریافت شد. رابط کاربری فوراً بارگذاری مجدد می‌شود؛ برای اعمال تغییرات کد دسکتاپ یک‌بار برنامه را ری‌استارت/بیلد کنید."
            : "بروزرسانی با موفقیت انجام شد. برنامه برای نمایش تغییرات جدید بارگذاری مجدد می‌شود.";

        return new UpdateApplyResult(
            Ok: true,
            Updated: true,
            NeedsReload: true,
            NeedsRestart: desktopCodeChanged,
            FromSha: ShortSha(beforeSha),
            ToSha: ShortSha(afterSha),
            Message: summary,
            Details: pull.Output);
    }

    private async Task<int> TryGetAheadCountAsync(string baseSha, string headSha, CancellationToken ct)
    {
        try
        {
            var url = $"https://api.github.com/repos/{DefaultOwner}/{DefaultRepo}/compare/{baseSha}...{headSha}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            ApplyOptionalAuth(req);
            using var res = await Http.SendAsync(req, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) return 0;

            await using var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            return doc.RootElement.TryGetProperty("ahead_by", out var a) && a.TryGetInt32(out var n) ? n : 0;
        }
        catch
        {
            return 0;
        }
    }

    private async Task<string> GetCurrentShaAsync(CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(_repoRoot))
        {
            var res = await RunGitAsync(_repoRoot, "rev-parse HEAD", ct).ConfigureAwait(false);
            if (res.Ok && !string.IsNullOrWhiteSpace(res.Output))
                return res.Output.Trim();
        }

        try
        {
            if (File.Exists(_stateFilePath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(_stateFilePath, Encoding.UTF8));
                if (doc.RootElement.TryGetProperty("sha", out var s))
                    return s.GetString() ?? string.Empty;
            }
        }
        catch { }

        return string.Empty;
    }

    private void SaveLastState(string sha)
    {
        try
        {
            var json = JsonSerializer.Serialize(new
            {
                sha,
                updatedAtUtc = DateTime.UtcNow.ToString("O")
            });
            File.WriteAllText(_stateFilePath, json, Encoding.UTF8);
        }
        catch { }
    }

    private static void TrySyncWwwrootToBaseDir(string repoRoot)
    {
        try
        {
            var srcDir = Path.Combine(repoRoot, "src", "ClubOS.Desktop", "wwwroot-react");
            var dstDir = Path.Combine(AppContext.BaseDirectory, "wwwroot-react");
            if (!Directory.Exists(srcDir)) return;
            if (string.Equals(Path.GetFullPath(srcDir), Path.GetFullPath(dstDir), StringComparison.OrdinalIgnoreCase))
                return;

            Directory.CreateDirectory(dstDir);
            foreach (var file in Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(srcDir, file);
                var target = Path.Combine(dstDir, rel);
                var parent = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                File.Copy(file, target, overwrite: true);
            }
        }
        catch { }
    }

    private static void ApplyOptionalAuth(HttpRequestMessage req)
    {
        var token = Environment.GetEnvironmentVariable("CLUBOS_GITHUB_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        }
    }

    private static string? FindRepoRoot()
    {
        var starts = new[]
        {
            AppContext.BaseDirectory,
            Environment.CurrentDirectory
        };

        foreach (var start in starts)
        {
            var dir = new DirectoryInfo(start);
            for (var i = 0; i < 8 && dir is not null; i++)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, ".git")) &&
                    File.Exists(Path.Combine(dir.FullName, "ClubOS.sln")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }

        return null;
    }

    private static async Task<(bool Ok, string Output)> RunGitAsync(string workDir, string args, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo("git", args)
            {
                WorkingDirectory = workDir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";

            using var proc = Process.Start(psi);
            if (proc is null) return (false, "git executable could not be started.");

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = proc.StandardError.ReadToEndAsync(ct);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(45));

            await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            var combined = string.Join("\n", new[] { stdout.Trim(), stderr.Trim() }.Where(s => !string.IsNullOrEmpty(s)));

            return (proc.ExitCode == 0, combined);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static string ShortSha(string sha)
        => string.IsNullOrWhiteSpace(sha) ? "نامشخص" : (sha.Length > 7 ? sha[..7] : sha);
}
