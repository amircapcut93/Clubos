using ClubOS.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;

namespace ClubOS.Desktop.Services;

/// <summary>
/// DI wrapper around <see cref="BornaLiveReadOnlyProbe"/> reading optional BornaLive:ConnectionString from configuration.
/// </summary>
public sealed class LiveBornaReadOnlyProbeService
{
    private readonly BornaLiveReadOnlyProbe _inner;

    public LiveBornaReadOnlyProbeService(IConfiguration config)
    {
        _inner = new BornaLiveReadOnlyProbe(config["BornaLive:ConnectionString"]);
    }

    public bool IsConfiguredInSettings => _inner.IsConfiguredInSettings;

    public string ConfiguredTargetLabel => _inner.ConfiguredTargetLabel;

    public BornaLiveProbeResultDto? LastResult => _inner.LastResult;

    public void ClearLastResult() => _inner.ClearLastResult();

    public Task<BornaLiveProbeResultDto> ProbeAsync(
        bool confirmLiveTest,
        string? overrideConnectionString = null,
        CancellationToken ct = default)
        => _inner.ProbeAsync(confirmLiveTest, overrideConnectionString, ct);
}
