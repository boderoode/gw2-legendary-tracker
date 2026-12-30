using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Gw2LegendaryTracker.App.Native;

/// <summary>A crop relative to one GW2 client, always in physical pixels. Never persisted.</summary>
internal sealed partial record GameLogRegion(nint Window, int ProcessId, Int32Rect Client, Int32Rect Crop)
{
    public static GameLogRegion? Find()
    {
        var clients = Process.GetProcessesByName("Gw2-64");
        try
        {
            if (clients.Length != 1)
            {
                return null;
            }

            var handle = clients[0].MainWindowHandle;
            return Bounds(handle) is { } rect ? new(handle, clients[0].Id, rect, default) : null;
        }
        finally
        {
            foreach (var client in clients)
            {
                client.Dispose();
            }
        }
    }

    private static Int32Rect? Bounds(nint handle)
    {
        if (handle == 0 || IsIconic(handle) || !GetClientRect(handle, out var rect) ||
            !ClientToScreen(handle, out var origin) || rect.Right <= 0 || rect.Bottom <= 0)
        {
            return null;
        }

        return new Int32Rect(origin.X, origin.Y, rect.Right, rect.Bottom);
    }

    public bool Foreground => GetForegroundWindow() == Window;

    internal static Int32Rect? ForegroundBounds(uint processId)
    {
        var handle = GetForegroundWindow();
        return processId != 0 && GetWindowThreadProcessId(handle, out var pid) != 0 && pid == processId
            ? Bounds(handle) : null;
    }

    public bool CanRead()
    {
        if (GetForegroundWindow() != Window || GetWindowThreadProcessId(Window, out var pid) == 0 || pid != ProcessId ||
            Bounds(Window) != Client || Crop.Width is < 16 or > 1600 || Crop.Height is < 16 or > 800 ||
            Crop.X < 0 || Crop.Y < 0 || Crop.X + Crop.Width > Client.Width || Crop.Y + Crop.Height > Client.Height)
        {
            return false;
        }

        return true;
    }

    public BitmapSource? Capture()
    {
        if (!CanRead())
        {
            return null;
        }

        var screen = GetDC(0);
        if (screen == 0)
        {
            return null;
        }

        var dc = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, Crop.Width, Crop.Height);
        try
        {
            if (dc == 0 || bitmap == 0)
            {
                return null;
            }

            var previous = SelectObject(dc, bitmap);
            var ok = BitBlt(dc, 0, 0, Crop.Width, Crop.Height, screen, Client.X + Crop.X, Client.Y + Crop.Y, 0x00CC0020);
            SelectObject(dc, previous);
            if (!ok || !CanRead())
            {
                return null;
            }

            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            if (bitmap != 0)
            {
                _ = DeleteObject(bitmap);
            }

            if (dc != 0)
            {
                _ = DeleteDC(dc);
            }

            _ = ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Origin { public int X, Y; }

    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint window, out int pid);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsIconic(nint window);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetClientRect(nint window, out Rect rect);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool ClientToScreen(nint window, out Origin point);
    [LibraryImport("user32.dll")] private static partial nint GetDC(nint window);
    [LibraryImport("user32.dll")] private static partial int ReleaseDC(nint window, nint dc);
    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleBitmap(nint dc, int width, int height);
    [LibraryImport("gdi32.dll")] private static partial nint SelectObject(nint dc, nint obj);
    [LibraryImport("gdi32.dll")] private static partial int DeleteObject(nint obj);
    [LibraryImport("gdi32.dll")] private static partial int DeleteDC(nint dc);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
}
