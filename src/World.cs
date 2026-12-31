using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Kingfisher
{
    /// <summary>Something the bird can stand on: the top of a window, or the ground when Window is zero.</summary>
    internal sealed record Surface(IntPtr Window, int Left, int Right, int Y)
    {
        public bool IsWindow => Window != IntPtr.Zero;
    }

    /// <summary>Read-only view of the desktop. It never sends anything to other windows.</summary>
    internal static class World
    {
        /// <summary>Every bird's own window. Birds never count as covering what is behind them.</summary>
        public static readonly HashSet<IntPtr> Birds = new();

        public static Rectangle AreaAt(double x, double y) => Screen.FromPoint(new Point((int)x, (int)y)).WorkingArea;

        public static Surface GroundAt(double x, double y)
        {
            var a = AreaAt(x, y);
            return new Surface(IntPtr.Zero, a.Left, a.Right, a.Bottom);
        }

        /// <summary>The window's top edge right now, or null if it can't be perched on.</summary>
        public static Surface? TopOf(IntPtr h)
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.IsZoomed(h)) return null;
            if (Native.DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return null;
            if (Native.DwmGetWindowAttribute(h, 9, out Native.Rc r, Marshal.SizeOf<Native.Rc>()) != 0) return null;
            return new Surface(h, r.Left, r.Right, r.Top);
        }

        /// <summary>True when the window's edge is visible at x, not covered by another window.</summary>
        public static bool IsExposed(Surface s, double x)
        {
            var hit = Native.GetAncestor(Native.WindowFromPoint(new Native.Pt((int)x, s.Y + 8)), 2);
            return hit == s.Window || Birds.Contains(hit);
        }

        public static List<Surface> Windows(int birdHeight)
        {
            var found = new List<Surface>();
            Native.EnumWindows((h, _) =>
            {
                const int ToolWindow = 0x80, ClickThrough = 0x20;
                if (Birds.Contains(h) || Native.GetWindowTextLength(h) == 0) return true;
                if ((Native.GetWindowLong(h, -20) & (ToolWindow | ClickThrough)) != 0) return true;
                var name = new StringBuilder(64);
                Native.GetClassName(h, name, 64);
                if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return true;
                if (TopOf(h) is { } s && s.Right - s.Left > birdHeight * 2)
                {
                    var area = AreaAt((s.Left + s.Right) / 2.0, s.Y);
                    if (s.Y - birdHeight > area.Top && s.Y < area.Bottom - birdHeight) found.Add(s);
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }
    }
}
