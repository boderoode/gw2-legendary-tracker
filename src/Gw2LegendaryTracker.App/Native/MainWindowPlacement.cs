using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Gw2LegendaryTracker.Core.Logging;

namespace Gw2LegendaryTracker.App.Native;

/// <summary>Device-local placement. Keep workspace coordinates in pixels across monitors with different DPI.</summary>
internal static partial class MainWindowPlacement
{
    private const int Maximized = 3;
    private const int Normal = 1;
    private const int RestoreToMaximized = 2;

    private sealed record Bounds(int Left, int Top, int Right, int Bottom, bool IsMaximized);

    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        internal int Length, Flags, ShowCommand;
        internal int MinX, MinY, MaxX, MaxY;
        internal int Left, Top, Right, Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowPlacement(nint window, ref Placement placement);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPlacement(nint window, in Placement placement);

    internal static void Attach(Window window, string path, IAppLog log)
    {
        var handle = new WindowInteropHelper(window);
        var bounds = Read(path, log);
        if (bounds is not null)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.SourceInitialized += (_, _) =>
            {
                // Windows adjusts an off-screen restore rectangle if the previous monitor was removed.
                var placement = new Placement
                {
                    Length = Marshal.SizeOf<Placement>(),
                    ShowCommand = bounds.IsMaximized ? Maximized : Normal,
                    Left = bounds.Left,
                    Top = bounds.Top,
                    Right = bounds.Right,
                    Bottom = bounds.Bottom,
                    MinX = -1,
                    MinY = -1,
                    MaxX = -1,
                    MaxY = -1,
                };
                SetWindowPlacement(handle.Handle, in placement);
            };
        }

        window.Closing += (_, _) =>
        {
            var placement = new Placement { Length = Marshal.SizeOf<Placement>() };
            if (!GetWindowPlacement(handle.Handle, ref placement))
            {
                return;
            }

            var saved = new Bounds(placement.Left, placement.Top, placement.Right, placement.Bottom,
                placement.ShowCommand == Maximized || (placement.Flags & RestoreToMaximized) != 0);
            try
            {
                File.WriteAllText(path, JsonSerializer.Serialize(saved));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.Failure("Could not save main window position", ex);
            }
        };
    }

    private static Bounds? Read(string path, IAppLog log)
    {
        try
        {
            var saved = File.Exists(path) ? JsonSerializer.Deserialize<Bounds>(File.ReadAllText(path)) : null;
            return saved is not null && (long)saved.Right - saved.Left is >= 320 and <= 32768
                && (long)saved.Bottom - saved.Top is >= 240 and <= 32768 ? saved : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Failure("Could not restore main window position", ex);
            return null;
        }
    }
}
