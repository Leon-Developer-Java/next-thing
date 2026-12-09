using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using PixelRect = System.Drawing.Rectangle;
using PixelPoint = System.Drawing.Point;

namespace NextThing
{
    internal sealed class EditorWindow : Window
    {
        private readonly Preferences draft;
        private readonly OverlayWindow overlay;
        private readonly Action<Preferences> persist;
        internal readonly FrameworkElement Panel;
        private readonly TextBox task;
        private readonly Slider alpha;
        private readonly RadioButton[] themes = new RadioButton[3];
        private readonly CheckBox layout;
        private readonly Button save;
        private string error;
        private bool positioned;

        internal T Part<T>(string name) where T : FrameworkElement { return (T)Panel.FindName(name); }

        internal EditorWindow(Preferences draft, OverlayWindow overlay, Action<Preferences> persist, bool adjust)
        {
            this.draft = draft;
            this.overlay = overlay;
            this.persist = persist;
            Title = "下一件事";
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
            FontSize = 14;
            Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
            WindowStyle = WindowStyle.ToolWindow;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SizeToContent = SizeToContent.Height;
            Display display = Native.Resolve(draft.TaskbarLeft ? "" : draft.Monitor);
            Width = Math.Min(430, display.Work.Width / display.Scale);
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("NextThing.Editor.xaml"))
                Panel = (FrameworkElement)XamlReader.Load(stream);
            Panel.MaxHeight = Math.Max(100, display.Work.Height / display.Scale - 50);
            Content = Panel;
            task = Part<TextBox>("Task");
            alpha = Part<Slider>("Alpha");
            layout = Part<CheckBox>("LayoutMode");
            save = Part<Button>("Save");
            task.Text = draft.Text;
            alpha.Value = draft.Opacity;
            layout.IsChecked = adjust && !draft.TaskbarLeft;
            for (int i = 0; i < themes.Length; ++i)
            {
                themes[i] = Part<RadioButton>("Theme" + i);
                themes[i].IsChecked = i == draft.Theme;
                themes[i].Checked += delegate { Preview(); };
            }
            task.TextChanged += delegate { Preview(); };
            alpha.ValueChanged += delegate { Preview(); };
            layout.Checked += delegate { Preview(); };
            layout.Unchecked += delegate { Preview(); };
            Part<Button>("Dock").Click += delegate { draft.Docked = true; Preview(); };
            Part<Button>("DefaultSize").Click += delegate {
                draft.Width[draft.Theme] = Themes.Width[draft.Theme];
                draft.Height[draft.Theme] = Themes.Height[draft.Theme]; Preview();
            };
            save.Click += delegate { SaveDraft(); };
            Part<Button>("Cancel").Click += delegate { Close(); };
            overlay.Face.FitChanged += FitChanged;
            Closed += delegate { overlay.Face.FitChanged -= FitChanged; };
            ContentRendered += delegate {
                PlaceNearOverlay();
                positioned = true;
                if (!adjust) FocusInput();
            };
            SizeChanged += delegate {
                if (positioned) Dispatcher.BeginInvoke(new Action(KeepOnScreen));
            };
            PreviewKeyDown += Keys;
            SetTaskbarMode(draft.TaskbarLeft);
        }

        internal void FocusInput()
        {
            task.Focus();
            Keyboard.Focus(task);
            task.SelectAll();
        }
        internal void OpenLayout() { if (layout.IsEnabled) { layout.IsChecked = true; layout.Focus(); } }
        internal void SetTaskbarMode(bool enabled)
        {
            draft.TaskbarLeft = enabled;
            if (enabled) layout.IsChecked = false;
            layout.IsEnabled = !enabled;
            layout.Content = enabled ? "当前位置为任务栏左侧，可在托盘菜单切换" : "调整位置与大小";
            Preview();
        }

        private void KeepOnScreen()
        {
            if (!IsVisible) return;
            IntPtr handle = new WindowInteropHelper(this).Handle;
            PixelRect box = Native.Bounds(handle);
            Display screen = Native.At(new PixelPoint(box.Left + box.Width / 2, box.Top + box.Height / 2));
            PixelRect inside = Placement.MoveTo(box.Location, box.Size, screen);
            if (inside != box) Native.Place(handle, inside);
        }
        private void PlaceNearOverlay()
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            Display screen = Native.Resolve(draft.TaskbarLeft ? "" : draft.Monitor);
            PixelRect card = Native.Bounds(overlay.DisplayHandle);
            int gap = screen.Px(14), w = screen.Px(ActualWidth), h = screen.Px(ActualHeight);
            int x = card.Left - gap - w, y = card.Bottom - h;
            if (draft.TaskbarLeft) { x = card.Left; y = card.Top - gap - h; }
            else if (x < screen.Work.Left)
            {
                if (card.Right + gap + w <= screen.Work.Right) x = card.Right + gap;
                else
                {
                    x = card.Left;
                    y = card.Top - gap - h;
                    if (y < screen.Work.Top) y = card.Bottom + gap;
                }
            }
            Native.Place(handle, Placement.MoveTo(new PixelPoint(x, y), new System.Drawing.Size(w, h), screen));
        }
        private void Preview()
        {
            error = null;
            draft.Text = task.Text;
            draft.Opacity = (int)Math.Round(alpha.Value);
            for (int i = 0; i < themes.Length; i++)
                if (themes[i] != null && themes[i].IsChecked == true) draft.Theme = i;
            Part<TextBlock>("AlphaValue").Text = draft.Opacity + "%";
            Part<TextBlock>("Count").Text = task.Text.Length + " / " + task.MaxLength;
            bool adjust = layout.IsChecked == true;
            Part<StackPanel>("LayoutTools").Visibility = adjust ? Visibility.Visible : Visibility.Collapsed;
            overlay.Apply(draft, adjust);
            save.IsEnabled = !String.IsNullOrWhiteSpace(task.Text);
            UpdateNotice();
        }
        private void FitChanged(object sender, EventArgs e) { UpdateNotice(); }
        private void UpdateNotice()
        {
            TextBlock notice = Part<TextBlock>("Notice");
            string message = error;
            if (message == null && String.IsNullOrWhiteSpace(draft.Text)) message = "写下一件要做的事，就能保存。";
            if (message == null && overlay.Face.Overflow) message = draft.TaskbarLeft
                ? "任务栏只显示一行，较长的提醒会省略。可在上方查看完整文字。"
                : "文字超出当前尺寸，末尾会显示省略号。可以放大提示窗或缩短文字。";
            notice.Text = message ?? "";
            notice.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        }
        private void Keys(object sender, KeyEventArgs e)
        {
            // An IME owns its composition keys. Plain Enter remains available for a line break.
            if (e.Key == Key.ImeProcessed) return;
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                SaveDraft();
            }
            else if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                Close();
            }
        }
        private void SaveDraft()
        {
            if (!save.IsEnabled) return;
            Preferences next = draft.Copy();
            next.Text = next.Text.Trim();
            try { persist(next); }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException ||
                    ex is System.Xml.XmlException || ex is ArgumentException)) throw;
                error = "保存失败。请检查本地设置文件的写入权限或提醒文字，再点保存。";
                UpdateNotice();
                return;
            }
            Close();
        }
    }
}
