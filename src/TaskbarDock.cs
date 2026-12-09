using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace NextThing
{
    internal static class TaskbarDock
    {
        private delegate bool EnumWindowProc(IntPtr hwnd, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowProc callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);

        private static string ClassName(IntPtr hwnd)
        {
            StringBuilder text = new StringBuilder(128);
            GetClassName(hwnd, text, text.Capacity);
            return text.ToString();
        }

        internal static Rectangle Locate(Display screen, double requestedWidth, out IntPtr bar, out bool inside)
        {
            inside = false;
            bar = FindWindow("Shell_TrayWnd", null);
            if (bar == IntPtr.Zero || !IsWindowVisible(bar)) return Rectangle.Empty;
            Rectangle bounds = Native.Bounds(bar);
            if (bounds.IsEmpty) return Rectangle.Empty;
            int groupLeft = bounds.Right;
            int widgetsRight = bounds.Left;
            bool groupKnown = false;
            EnumChildWindows(bar, delegate(IntPtr child, IntPtr ignored) {
                if (!IsWindowVisible(child)) return true;
                string cls = ClassName(child);
                bool group = cls == "MSTaskSwWClass" || cls == "MSTaskListWClass" ||
                    cls == "ReBarWindow32" || cls == "Start" || cls == "TraySearchControl";
                bool widget = cls.IndexOf("Widget", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!group && !widget) return true;
                Rectangle rect = Rectangle.Intersect(bounds, Native.Bounds(child));
                if (rect.Width <= 0 || rect.Height <= 0) return true;
                if (group) { groupKnown = true; groupLeft = Math.Min(groupLeft, rect.Left); }
                if (widget && rect.Left < bounds.Left + bounds.Width / 3) widgetsRight = Math.Max(widgetsRight, rect.Right);
                return true;
            }, IntPtr.Zero);
            return Calculate(screen, bounds, groupKnown ? (int?)groupLeft : null, widgetsRight, requestedWidth, out inside);
        }

        internal static Rectangle Calculate(Display screen, Rectangle bar, int? groupLeft, int widgetsRight,
            double requestedWidth, out bool inside)
        {
            inside = false;
            Rectangle visible = Rectangle.Intersect(screen.Bounds, bar);
            bool horizontal = bar.Width >= bar.Height;
            bool collapsed = horizontal ? visible.Height < Math.Max(screen.Px(16), bar.Height * .8)
                                        : visible.Width < Math.Max(screen.Px(16), bar.Width * .8);
            if (collapsed || visible.Width <= 0 || visible.Height <= 0) return Rectangle.Empty;
            int margin = screen.Px(8);
            int preferred = screen.Px(Preferences.Clamp(requestedWidth, 96, 326));
            bool bottom = horizontal && Math.Abs(visible.Bottom - screen.Bounds.Bottom) <= screen.Px(3);
            if (bottom && groupLeft.HasValue)
            {
                // Widgets can share a single XAML surface with the rest of the bar. Reserve their
                // left-hand slot even when Explorer doesn't expose a separate widgets window.
                int left = Math.Max(visible.Left + screen.Px(192), widgetsRight + margin);
                int right = Math.Min(groupLeft.Value - margin, visible.Left + visible.Width / 2);
                int width = Math.Min(preferred, right - left);
                int height = Math.Min(screen.Px(30), visible.Height - screen.Px(4));
                if (width >= screen.Px(96) && height >= screen.Px(20))
                {
                    inside = true;
                    return new Rectangle(left, visible.Top + (visible.Height - height) / 2, width, height);
                }
            }
            // A left-aligned or unknown shell layout may leave no usable space before Start.
            return AboveBar(screen, preferred, bottom ? (int?)visible.Top : null);
        }

        internal static Rectangle AboveBar(Display screen, int preferred, int? barTop)
        {
            Rectangle work = screen.Work;
            int margin = screen.Px(8);
            int fallbackHeight = Math.Min(work.Height, screen.Px(30));
            int fallbackWidth = Math.Min(preferred, Math.Max(1, work.Width - 2 * margin));
            int lowerEdge = barTop.HasValue ? Math.Min(work.Bottom, barTop.Value) : work.Bottom;
            return new Rectangle(Math.Min(work.Right - fallbackWidth, work.Left + margin),
                Math.Max(work.Top, lowerEdge - margin - fallbackHeight), fallbackWidth, fallbackHeight);
        }

    }
}
