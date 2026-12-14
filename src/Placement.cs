using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Drawing;

namespace NextThing
{
    internal sealed class Display
    {
        internal string Id;
        internal Rectangle Work, Bounds;
        internal double Scale;
        internal bool Primary;
        internal int Px(double dip) { return (int)Math.Round(dip * Scale); }
    }

    internal static class Native
    {
        internal const int ExStyle = -20, Transparent = 0x20, ToolWindow = 0x80, AppWindow = 0x40000,
            Layered = 0x80000, NoActivate = 0x08000000;
        private const uint KeepOrder = 0x0004 | 0x0010 | 0x0200;
        [StructLayout(LayoutKind.Sequential)] internal struct RECT
        {
            internal int Left, Top, Right, Bottom;
            internal Rectangle Box { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MonitorInfo
        {
            internal int cb;
            internal RECT bounds, work;
            internal int flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string device;
        }
        private delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc cb, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
        [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int style);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT rect);
        [DllImport("user32.dll")] internal static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")] internal static extern bool ScreenToClient(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern IntPtr SetCapture(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern IntPtr GetCapture();
        [DllImport("user32.dll")] internal static extern bool ReleaseCapture();

        private static Display ReadMonitor(IntPtr monitor)
        {
            MonitorInfo info = new MonitorInfo();
            info.cb = Marshal.SizeOf(typeof(MonitorInfo));
            if (!GetMonitorInfo(monitor, ref info)) return null;
            uint x, y;
            double scale = GetDpiForMonitor(monitor, 0, out x, out y) == 0 ? x / 96.0 : 1.0;
            return new Display { Id = info.device, Work = info.work.Box, Bounds = info.bounds.Box, Scale = scale, Primary = (info.flags & 1) != 0 };
        }

        internal static Display Resolve(string device)
        {
            // (0,0) always lies on the primary screen. Avoid building a list on each tray poll.
            if (String.IsNullOrEmpty(device)) return At(Point.Empty);
            List<Display> screens = new List<Display>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr h, IntPtr dc, IntPtr r, IntPtr p)
            {
                Display screen = ReadMonitor(h);
                if (screen != null) screens.Add(screen);
                return true;
            }, IntPtr.Zero);
            return screens.Find(s => s.Id == device) ?? screens.Find(s => s.Primary) ?? At(new Point(0, 0));
        }
        internal static Display At(Point point)
        {
            return ReadMonitor(MonitorFromPoint(point, 2)) ??
                new Display { Id = "", Work = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea,
                    Bounds = System.Windows.Forms.Screen.PrimaryScreen.Bounds, Scale = 1, Primary = true };
        }
        internal static Rectangle Bounds(IntPtr hwnd)
        {
            RECT r;
            GetWindowRect(hwnd, out r);
            return r.Box;
        }
        internal static void Place(IntPtr hwnd, Rectangle box)
        {
            SetWindowPos(hwnd, IntPtr.Zero, box.X, box.Y, box.Width, box.Height, KeepOrder);
        }
        internal static bool PositionChild(IntPtr hwnd, Rectangle clientBox, bool firstShow)
        {
            const uint noActivate = 0x0010, show = 0x0040, noZOrder = 0x0004;
            return SetWindowPos(hwnd, IntPtr.Zero, clientBox.X, clientBox.Y, clientBox.Width, clientBox.Height,
                noActivate | (firstShow ? show : noZOrder));
        }
        internal static void SetOverlayInput(IntPtr hwnd, bool unlocked)
        {
            int original = GetWindowLong(hwnd, ExStyle);
            int style = (original | ToolWindow | NoActivate | Layered) & ~AppWindow;
            style = unlocked ? style & ~Transparent : style | Transparent;
            if (style == original) return;
            SetWindowLong(hwnd, ExStyle, style);
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, KeepOrder | 0x0001 | 0x0002 | 0x0020);
        }
    }

    [Flags]
    internal enum Edge { Move = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }

    internal static class Placement
    {
        private static int Limit(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(value, max));
        }
        internal static Rectangle For(Preferences p, Display d)
        {
            Rectangle work = d.Work;
            int w = Limit(d.Px(p.Width[p.Theme]), 1, work.Width);
            int h = Limit(d.Px(p.Height[p.Theme]), 1, work.Height);
            int roomX = work.Width - w, roomY = work.Height - h;
            int x = p.Docked ? Math.Max(0, roomX - d.Px(18)) : (int)Math.Round(p.AnchorX * roomX);
            int y = p.Docked ? Math.Max(0, roomY - d.Px(18)) : (int)Math.Round(p.AnchorY * roomY);
            return new Rectangle(work.X + x, work.Y + y, w, h);
        }
        internal static Rectangle MoveTo(Point topLeft, Size size, Display d)
        {
            int w = Math.Min(size.Width, d.Work.Width), h = Math.Min(size.Height, d.Work.Height);
            return new Rectangle(Limit(topLeft.X, d.Work.Left, d.Work.Right - w),
                Limit(topLeft.Y, d.Work.Top, d.Work.Bottom - h), w, h);
        }
        internal static Rectangle Resize(Rectangle start, int dx, int dy, Edge edge, Display d, int theme)
        {
            int l = start.Left, t = start.Top, r = start.Right, b = start.Bottom;
            int minW = Math.Min(d.Px(Themes.MinWidth[theme]), d.Work.Width);
            int minH = Math.Min(d.Px(Themes.MinHeight[theme]), d.Work.Height);
            if ((edge & Edge.Left) != 0) l = Limit(l + dx, d.Work.Left, r - minW);
            if ((edge & Edge.Right) != 0) r = Limit(r + dx, l + minW, d.Work.Right);
            if ((edge & Edge.Top) != 0) t = Limit(t + dy, d.Work.Top, b - minH);
            if ((edge & Edge.Bottom) != 0) b = Limit(b + dy, t + minH, d.Work.Bottom);
            return Rectangle.FromLTRB(l, t, r, b);
        }
        internal static void Remember(Preferences p, Display d, Rectangle box, bool sizeChanged)
        {
            p.Monitor = d.Id;
            p.Docked = false;
            p.AnchorX = Preferences.Clamp((double)(box.Left - d.Work.Left) / Math.Max(1, d.Work.Width - box.Width), 0, 1);
            p.AnchorY = Preferences.Clamp((double)(box.Top - d.Work.Top) / Math.Max(1, d.Work.Height - box.Height), 0, 1);
            if (sizeChanged)
            {
                p.Width[p.Theme] = Math.Max(Themes.MinWidth[p.Theme], box.Width / d.Scale);
                p.Height[p.Theme] = Math.Max(Themes.MinHeight[p.Theme], box.Height / d.Scale);
            }
        }
    }
}
