using System.Net;
using System.Net.Sockets;
using System.Text;
using ClubOS.Core.Interfaces;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;

namespace ClubOS.Tests;

[CollectionDefinition(nameof(TerminalTimingCollection), DisableParallelization = true)]
public sealed class TerminalTimingCollection;

[Collection(nameof(TerminalTimingCollection))]
public sealed class TerminalListenerResilienceTests
{
    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static async Task<string> ScanAsync(int port, string payload)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        await using var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(payload));
        var buffer = new byte[16];
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var read = await stream.ReadAsync(buffer, cts.Token);
        return Encoding.ASCII.GetString(buffer, 0, read);
    }

    [Fact]
    public async Task Terminal_GetsReply_EvenWhenHandlerIsSlowerThanReceiveTimeout()
    {
        var options = new HardwareRuntimeOptions { AccessTerminal101Port = FreePort(), AccessTerminal102Port = FreePort(), ReceiveTimeoutMs = 1000, SendTimeoutMs = 1500 };
        using var listener = new ResilientAccessTerminalListener(options);
        listener.OnScanReceived += async _ => { await Task.Delay(1600); return new AccessDecisionResponse(true, 1, 5, 1, 9); };
        await listener.StartListeningAsync();

        Assert.Equal("1", await ScanAsync(options.AccessTerminal101Port, "501"));
    }

    [Fact]
    public async Task SecondListener_OnSamePort_FailsLoudly_InsteadOfHijacking()
    {
        var options = new HardwareRuntimeOptions { AccessTerminal101Port = FreePort(), AccessTerminal102Port = FreePort() };
        using var first = new ResilientAccessTerminalListener(options);
        using var second = new ResilientAccessTerminalListener(options);
        await first.StartListeningAsync();
        await second.StartListeningAsync();

        Assert.True(first.IsListening);
        Assert.False(second.IsListening);
        Assert.False(string.IsNullOrWhiteSpace(second.LastError));
    }

    [Fact]
    public async Task RawCustomFrames_AreNeverSent_WhileBuzzerFlagIsLocked()
    {
        var options = new HardwareRuntimeOptions { AllowNonLoopbackTargets = true, UseCustomBuzzerFrames = false };
        using var listener = new ResilientAccessTerminalListener(options);
        Assert.False(await listener.SendRawFrameAsync([0x55, 0xAA]));
        Assert.Null(listener.LastError);
    }
}
