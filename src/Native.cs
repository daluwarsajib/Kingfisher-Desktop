using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Runtime.CompilerServices { internal static class IsExternalInit { } }

namespace Kingfisher
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct Pt { public int X, Y; public Pt(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct Rc { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Blend { public byte Op, Flags, Alpha, Format; }
        public delegate bool EnumProc(IntPtr hwnd, IntPtr arg);

        [DllImport("user32")] public static extern bool EnumWindows(EnumProc proc, IntPtr arg);
        [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32")] public static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32")] public static extern IntPtr WindowFromPoint(Pt p);
        [DllImport("user32")] public static extern IntPtr GetAncestor(IntPtr h, int flag);
        [DllImport("user32")] public static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Rc value, int size);
        [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Pt pos, ref Pt size, IntPtr src, ref Pt srcPos, int key, ref Blend blend, int flags);

        /// <summary>Moves a layered window and gives it a new per-pixel-alpha picture.</summary>
        public static void Paint(IntPtr window, IntPtr bitmap, Point at, int side)
        {
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), old = SelectObject(mem, bitmap);
            Pt pos = new(at.X, at.Y), size = new(side, side), zero = new(0, 0);
            var blend = new Blend { Alpha = 255, Format = 1 };
            UpdateLayeredWindow(window, screen, ref pos, ref size, mem, ref zero, 0, ref blend, 2);
            SelectObject(mem, old);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
