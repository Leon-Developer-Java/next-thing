using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PixelPoint = System.Drawing.Point;
using PixelRect = System.Drawing.Rectangle;
using PixelSize = System.Drawing.Size;

namespace NextThing
{
    internal sealed class OverlayWindow : Window
    {
        internal readonly CardFace Face = new CardFace();
        private readonly Decorator desktop = new Decorator();
        private TaskbarSurface taskbar;
        private IntPtr failedParent;
        private DateTime retryAfter;
        private IntPtr hwnd;
        private bool unlocked, dragging, moved;
        private IntPtr pressedLabel;
        internal event Action LabelClicked;
        private readonly DispatcherTimer taskbarTimer;
        private double compactWidth, compactScale;
        private Edge edge;
        private PixelPoint startCursor;
        private PixelRect startBox;
        private Display startDisplay;
        internal bool Dragging { get { return dragging; } }
        internal IntPtr DisplayHandle { get { return taskbar == null ? hwnd : taskbar.Handle; } }

        internal OverlayWindow(Preferences state)
        {
            Title = "下一件事 · 桌面提醒";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowActivated = false;
            ShowInTaskbar = false;
            Focusable = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = state.Width[state.Theme]; Height = state.Height[state.Theme];
            Face.State = state;
            desktop.Child = Face;
            Content = desktop;
            taskbarTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            taskbarTimer.Tick += delegate { RefreshPlacement(); };
            Closed += delegate { taskbarTimer.Stop(); ReleaseTaskbar(); };
            SourceInitialized += delegate {
                hwnd = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(hwnd).AddHook(Messages);
                Native.SetOverlayInput(hwnd, unlocked);
            };
        }

        internal void Start()
        {
            new WindowInteropHelper(this).EnsureHandle();
            Apply(Face.State, false);
        }
        internal void Apply(Preferences state, bool layout)
        {
            if (dragging) EndDrag();
            Face.State = state;
            unlocked = layout && !state.TaskbarLeft;
            Face.Unlocked = unlocked;
            compactScale = 0;
            taskbarTimer.IsEnabled = state.TaskbarLeft;
            if (hwnd != IntPtr.Zero) Native.SetOverlayInput(hwnd, unlocked || state.TaskbarLeft);
            Cursor = unlocked ? Cursors.SizeAll : state.TaskbarLeft ? Cursors.Hand : Cursors.Arrow;
            RefreshPlacement();
            Face.InvalidateVisual();
        }
        internal void RefreshPlacement()
        {
            if (hwnd == IntPtr.Zero || dragging) return;
            bool compact = Face.State.TaskbarLeft;
            Display screen = Native.Resolve(compact ? "" : Face.State.Monitor);
            Face.SyncDisplayScale(screen.Scale);
            PixelRect box;
            if (compact)
            {
                if (compactScale != screen.Scale)
                {
                    compactWidth = Face.CompactWidth(screen.Scale);
                    compactScale = screen.Scale;
                }
                IntPtr bar;
                bool inside;
                box = TaskbarDock.Locate(screen, compactWidth, out bar, out inside);
                if (box.IsEmpty)
                {
                    // A child follows its parent during auto-hide and shell animations.
                    if (taskbar != null && !taskbar.AttachedTo(bar)) ReleaseTaskbar();
                    if (taskbar != null) Face.SetHostHidden(true);
                    if (IsVisible) Hide();
                    return;
                }
                Face.SetHostHidden(false);
                if (inside && ShowInTaskbarSlot(bar, box)) return;
                if (inside) box = TaskbarDock.AboveBar(screen, box.Width, Native.Bounds(bar).Top);
            }
            else
            {
                Face.SetHostHidden(false);
                box = Placement.For(Face.State, screen);
            }
            ReleaseTaskbar();
            if (desktop.Child == null) desktop.Child = Face;
            if (Native.Bounds(hwnd) != box) Native.Place(hwnd, box);
            if (!IsVisible) { Show(); if (Native.Bounds(hwnd) != box) Native.Place(hwnd, box); }
        }

        private bool ShowInTaskbarSlot(IntPtr bar, PixelRect box)
        {
            if (taskbar != null && !taskbar.AttachedTo(bar)) ReleaseTaskbar();
            if (taskbar == null && failedParent == bar && DateTime.UtcNow < retryAfter) return false;
            try
            {
                if (taskbar == null) taskbar = new TaskbarSurface(bar, box, LabelInput);
                if (desktop.Child != null) desktop.Child = null;
                taskbar.Present(Face, box);
                Face.SyncDisplayScale(compactScale);
                if (IsVisible) Hide();
                failedParent = IntPtr.Zero;
                return true;
            }
            catch (Win32Exception)
            {
                ReleaseTaskbar();
                failedParent = bar;
                retryAfter = DateTime.UtcNow.AddSeconds(5);
                return false;
            }
        }
        private void ReleaseTaskbar()
        {
            if (taskbar == null) return;
            taskbar.Dispose();
            taskbar = null;
        }
        private IntPtr Messages(IntPtr handle, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (Face.State.TaskbarLeft) return LabelInput(handle, message, w, l, ref handled);
            if (message == 0x0021) { handled = true; return new IntPtr(3); } // MA_NOACTIVATE
            if (message == 0x0084 && !unlocked) { handled = true; return new IntPtr(-1); } // HTTRANSPARENT
            if (!unlocked) return IntPtr.Zero;
            if (message == 0x0215 && dragging) { EndDrag(); return IntPtr.Zero; } // WM_CAPTURECHANGED
            if (message != 0x0200 && message != 0x0201 && message != 0x0202) return IntPtr.Zero;
            // Mouse messages contain signed client pixels, including positions outside the window while captured.
            int packed = unchecked((int)l.ToInt64());
            PixelPoint point = new PixelPoint((short)(packed & 0xffff), (short)(packed >> 16));
            Native.ClientToScreen(handle, ref point);
            if (message == 0x0201)
            {
                BeginDrag(point);
                handled = true;
            }
            else if (dragging)
            {
                if (message == 0x0202 || (w.ToInt64() & 1) != 0) MoveDrag(point);
                if (message == 0x0202 || (w.ToInt64() & 1) == 0) EndDrag();
                handled = true;
            }
            else if (message == 0x0200)
            {
                Cursor = CursorFor(EdgeAt(point, Native.Bounds(hwnd), Native.At(point)));
            }
            return IntPtr.Zero;
        }

        // Only the compact label accepts clicks. Never activate Explorer or focus the label.
        private IntPtr LabelInput(IntPtr handle, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            switch (message)
            {
                case 0x0084: handled = true; return new IntPtr(1); // HTCLIENT
                case 0x0021: handled = true; return new IntPtr(3); // MA_NOACTIVATE
                case 0x0020:
                    System.Windows.Forms.Cursor.Current = System.Windows.Forms.Cursors.Hand;
                    handled = true;
                    return new IntPtr(1);
                case 0x0201: // WM_LBUTTONDOWN
                    pressedLabel = handle;
                    Native.SetCapture(handle);
                    handled = true;
                    break;
                case 0x0215: // WM_CAPTURECHANGED
                    if (pressedLabel == handle) pressedLabel = IntPtr.Zero;
                    break;
                case 0x0202:
                    if (pressedLabel != handle) break;
                    pressedLabel = IntPtr.Zero;
                    if (Native.GetCapture() == handle) Native.ReleaseCapture();
                    int xy = unchecked((int)l.ToInt64());
                    var point = new PixelPoint((short)xy, (short)(xy >> 16));
                    if (Native.ClientToScreen(handle, ref point) && Native.Bounds(handle).Contains(point))
                        Dispatcher.BeginInvoke(new Action(delegate {
                            if (Face.State.TaskbarLeft && LabelClicked != null) LabelClicked();
                        }));
                    handled = true;
                    break;
            }
            return IntPtr.Zero;
        }

        private static Edge EdgeAt(PixelPoint point, PixelRect box, Display display)
        {
            Edge hit = Edge.Move;
            int grip = display.Px(10);
            if (point.X <= box.Left + grip) hit |= Edge.Left;
            else if (point.X >= box.Right - grip) hit |= Edge.Right;
            if (point.Y <= box.Top + grip) hit |= Edge.Top;
            else if (point.Y >= box.Bottom - grip) hit |= Edge.Bottom;
            return hit;
        }
        private static Cursor CursorFor(Edge hit)
        {
            if (hit == (Edge.Left | Edge.Top) || hit == (Edge.Right | Edge.Bottom)) return Cursors.SizeNWSE;
            if (hit == (Edge.Left | Edge.Bottom) || hit == (Edge.Right | Edge.Top)) return Cursors.SizeNESW;
            if ((hit & (Edge.Left | Edge.Right)) != 0) return Cursors.SizeWE;
            if ((hit & (Edge.Top | Edge.Bottom)) != 0) return Cursors.SizeNS;
            return Cursors.SizeAll;
        }
        private void BeginDrag(PixelPoint point)
        {
            startCursor = point;
            startBox = Native.Bounds(hwnd);
            startDisplay = Native.At(point);
            edge = EdgeAt(point, startBox, startDisplay);
            moved = false;
            Native.SetCapture(hwnd);
            dragging = Native.GetCapture() == hwnd;
        }
        private void MoveDrag(PixelPoint cursor)
        {
            int dx = cursor.X - startCursor.X, dy = cursor.Y - startCursor.Y;
            if (!moved && dx == 0 && dy == 0) return;
            moved = true;
            Preferences p = Face.State;
            PixelRect box;
            Display target;
            if (edge == Edge.Move)
            {
                target = Native.At(cursor);
                double scale = target.Scale / startDisplay.Scale;
                PixelPoint top = new PixelPoint(cursor.X - (int)Math.Round((startCursor.X - startBox.Left) * scale),
                    cursor.Y - (int)Math.Round((startCursor.Y - startBox.Top) * scale));
                box = Placement.MoveTo(top, new PixelSize(target.Px(p.Width[p.Theme]), target.Px(p.Height[p.Theme])), target);
            }
            else
            {
                target = startDisplay;
                box = Placement.Resize(startBox, dx, dy, edge, target, p.Theme);
            }
            Placement.Remember(p, target, box, edge != Edge.Move);
            Face.SyncDisplayScale(target.Scale);
            Native.Place(hwnd, box);
        }
        private void EndDrag()
        {
            dragging = false;
            if (Native.GetCapture() == hwnd) Native.ReleaseCapture();
            if (moved) RefreshPlacement();
        }
    }
}
