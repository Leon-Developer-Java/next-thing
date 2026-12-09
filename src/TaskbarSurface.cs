using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace NextThing
{
    // This child HWND and its WPF content belong to our process. Windows composes it
    // with its taskbar parent, including when Explorer switches foreground windows.
    internal sealed class TaskbarSurface : IDisposable
    {
        private readonly HwndSource source;
        private readonly IntPtr parent;
        private bool shown;

        internal TaskbarSurface(IntPtr parent, Rectangle screenBox)
        {
            this.parent = parent;
            Rectangle client = ToClient(screenBox);
            const int child = 0x40000000, disabled = 0x08000000, clipSiblings = 0x04000000;
            HwndSourceParameters settings = new HwndSourceParameters("下一件事 · 任务栏提醒", client.Width, client.Height) {
                ParentWindow = parent, PositionX = client.Left, PositionY = client.Top,
                WindowStyle = child | disabled | clipSiblings,
                ExtendedWindowStyle = Native.Transparent | Native.NoActivate | 0x0004, // WS_EX_NOPARENTNOTIFY
                UsesPerPixelTransparency = true, TreatAsInputRoot = false,
                AcquireHwndFocusInMenuMode = false, HwndSourceHook = PassInput
            };
            source = new HwndSource(settings);
            source.SizeToContent = SizeToContent.Manual;
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
        }
        private static IntPtr PassInput(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message == 0x0084) { handled = true; return new IntPtr(-1); } // HTTRANSPARENT
            if (message == 0x0021) { handled = true; return new IntPtr(3); }  // MA_NOACTIVATE
            return IntPtr.Zero;
        }
        internal IntPtr Handle { get { return source.IsDisposed ? IntPtr.Zero : source.Handle; } }
        internal bool AttachedTo(IntPtr bar)
        {
            IntPtr handle = Handle;
            return parent == bar && handle != IntPtr.Zero && Native.GetParent(handle) == bar;
        }
        private Rectangle ToClient(Rectangle screenBox)
        {
            System.Drawing.Point origin = screenBox.Location;
            if (!Native.ScreenToClient(parent, ref origin)) throw new Win32Exception();
            return new Rectangle(origin, screenBox.Size);
        }
        internal void Present(CardFace face, Rectangle screenBox)
        {
            if (source.RootVisual != face) source.RootVisual = face;
            if (shown && Native.Bounds(Handle) == screenBox) return;
            if (!Native.PositionChild(Handle, ToClient(screenBox), !shown)) throw new Win32Exception();
            shown = true;
        }
        public void Dispose()
        {
            if (source.IsDisposed) return;
            source.RootVisual = null;
            source.Dispose();
        }
    }
}
