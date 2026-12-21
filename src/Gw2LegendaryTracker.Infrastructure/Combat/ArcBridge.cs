using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

public enum BridgeStatus { WaitingForGame, WaitingForPlugin, Connected, Unsupported, MultipleClients }

/// <summary>Read-only consumer of the arcdps-bhud v2 loopback broadcast. No game memory or external endpoints.</summary>
public sealed class ArcBridge
{
    private volatile BridgeStatus _status;

    public BridgeStatus Status => _status;

    public PersonalMeter Meter { get; } = new();
    public PracticeStrikes Strikes { get; } = new();

    public static int PortFor(int processId) => 0xc000 | ((processId + 1) & 0x3fff);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var clients = Process.GetProcessesByName("Gw2-64");
                int pid;
                try
                {
                    pid = clients.Length == 1 ? clients[0].Id : 0;
                }
                finally
                {
                    foreach (var client in clients)
                    {
                        client.Dispose();
                    }
                }

                if (pid == 0)
                {
                    _status = clients.Length == 0 ? BridgeStatus.WaitingForGame : BridgeStatus.MultipleClients;
                }
                else
                {
                    _status = BridgeStatus.WaitingForPlugin;
                    using var socket = new TcpClient(AddressFamily.InterNetwork);
                    await socket.ConnectAsync(IPAddress.Loopback, PortFor(pid), cancellationToken).ConfigureAwait(false);
                    Meter.Reset();
                    await ReceiveAsync(socket.GetStream(), cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                _status = BridgeStatus.WaitingForPlugin;
            }
            catch (Exception ex) when (ex is InvalidDataException or OverflowException)
            {
                _status = BridgeStatus.Unsupported;
            }

            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task ReceiveAsync(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var decoder = new ArcBridgeDecoder();
        var buffer = new byte[65536];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            while (true)
            {
                // ImGui messages act as a heartbeat even when the player is idle.
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                await stream.ReadExactlyAsync(buffer.AsMemory(0, 4), timeout.Token).ConfigureAwait(false);
                var length = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
                if (length == 0 || length > buffer.Length)
                {
                    throw new InvalidDataException("Invalid bridge frame size.");
                }

                await stream.ReadExactlyAsync(buffer.AsMemory(0, (int)length), timeout.Token).ConfigureAwait(false);
                if (decoder.DecodeHit(buffer.AsSpan(0, (int)length), out var directSkill) is { } sample)
                {
                    var now = Environment.TickCount64;
                    if (directSkill != 0) Strikes.Record(directSkill, now);
                    Meter.Record(sample, now);
                }

                if (buffer[0] is 1 or 2)
                {
                    _status = BridgeStatus.Connected;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _status = BridgeStatus.WaitingForPlugin;
        }
    }
}
