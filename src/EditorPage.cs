using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace NextThing
{
    internal sealed class EditorPage
    {
        private readonly Preferences draft;
        private readonly OverlayWindow overlay;
        private readonly Action<Preferences> persist;
        internal readonly FrameworkElement Panel;
        private readonly TextBox task;
        private readonly TextBox headPause;
        private readonly Slider alpha;
        private readonly RadioButton[] themes = new RadioButton[3];
        private readonly CheckBox layout;
        private readonly Button save;
        private string error;
        private bool pauseValid;
        private bool active;
        internal event Action Finished;

        internal T Part<T>(string name) where T : FrameworkElement { return (T)Panel.FindName(name); }

        internal EditorPage(Preferences draft, OverlayWindow overlay, Action<Preferences> persist, bool adjust)
        {
            this.draft = draft;
            this.overlay = overlay;
            this.persist = persist;
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("NextThing.Editor.xaml"))
                Panel = (FrameworkElement)XamlReader.Load(stream);
            task = Part<TextBox>("Task");
            headPause = Part<TextBox>("HeadPause");
            alpha = Part<Slider>("Alpha");
            layout = Part<CheckBox>("LayoutMode");
            save = Part<Button>("Save");
            task.Text = draft.Text;
            headPause.Text = draft.HeadPauseSeconds.ToString();
            alpha.Value = draft.Opacity;
            layout.IsChecked = adjust && !draft.TaskbarLeft;
            for (int i = 0; i < themes.Length; ++i)
            {
                themes[i] = Part<RadioButton>("Theme" + i);
                themes[i].IsChecked = i == draft.Theme;
                themes[i].Checked += delegate { Preview(); };
            }
            SetupScrollOption("ScrollRight", ScrollMode.LoopRight);
            SetupScrollOption("ScrollLeft", ScrollMode.LoopLeft);
            SetupScrollOption("ScrollBounce", ScrollMode.Bounce);
            task.TextChanged += delegate { Preview(); };
            headPause.TextChanged += delegate { Preview(); };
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
            SetTaskbarMode(draft.TaskbarLeft);
        }

        private void SetupScrollOption(string name, ScrollMode mode)
        {
            RadioButton option = Part<RadioButton>(name);
            option.IsChecked = draft.Scrolling == mode;
            option.Checked += delegate {
                draft.Scrolling = mode;
                Preview();
            };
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

        internal void Resume()
        {
            if (active) return;
            active = true;
            overlay.Face.FitChanged += FitChanged;
            Preview();
        }

        internal void Suspend()
        {
            active = false;
            overlay.Face.FitChanged -= FitChanged;
        }

        internal void Close()
        {
            Suspend();
            if (Finished != null) Finished();
        }

        private void Preview()
        {
            error = null;
            draft.Text = task.Text;
            int seconds;
            pauseValid = int.TryParse(headPause.Text, out seconds) &&
                seconds >= Preferences.MinHeadPause && seconds <= Preferences.MaxHeadPause;
            if (pauseValid) draft.HeadPauseSeconds = seconds;
            draft.Opacity = (int)Math.Round(alpha.Value);
            for (int i = 0; i < themes.Length; i++)
                if (themes[i] != null && themes[i].IsChecked == true) draft.Theme = i;
            Part<TextBlock>("AlphaValue").Text = draft.Opacity + "%";
            Part<TextBlock>("Count").Text = task.Text.Length + " / " + task.MaxLength;
            bool adjust = layout.IsChecked == true;
            Part<StackPanel>("LayoutTools").Visibility = adjust ? Visibility.Visible : Visibility.Collapsed;
            if (active) overlay.Apply(draft, adjust);
            save.IsEnabled = pauseValid && !String.IsNullOrWhiteSpace(draft.CurrentTask);
            UpdateNotice();
        }
        private void FitChanged(object sender, EventArgs e) { UpdateNotice(); }
        private void UpdateNotice()
        {
            TextBlock notice = Part<TextBlock>("Notice");
            string message = error;
            if (message == null && !pauseValid)
                message = "句首停顿请输入 " + Preferences.MinHeadPause + " 至 " + Preferences.MaxHeadPause + " 秒之间的整数。";
            if (message == null && String.IsNullOrWhiteSpace(draft.CurrentTask)) message = "写下一件要做的事，就能保存。";
            Part<TextBlock>("ScrollHint").Text = overlay.Face.Overflow
                ? "当前提醒超出宽度，每次回到句首时暂停，再继续滚动。"
                : "文字超出显示宽度时才会滚动。";
            notice.Text = message ?? "";
            notice.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        }
        internal void Keys(object sender, KeyEventArgs e)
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
