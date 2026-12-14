using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace NextThing
{
    internal sealed class NotesWindow : Window
    {
        private readonly FrameworkElement panel;
        private readonly NoteStore store;
        private readonly TextBox body, query;
        private readonly ListBox results;
        private readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        private CancellationTokenSource search;
        private Note note;
        private bool loading, dirty, failed;
        internal EditorPage Editor { get; private set; }
        internal bool Editing { get; private set; }
        internal event Action PreviewEnded;
        private bool Browsing { get { return Part<Grid>("Library").Visibility == Visibility.Visible; } }
        internal T Part<T>(string name) where T : FrameworkElement { return (T)panel.FindName(name); }

        internal NotesWindow(string folder, Action settings, IntPtr label = default(IntPtr))
        {
            store = new NoteStore(folder);
            Title = "快速记事 · 下一件事";
            ShowInTaskbar = false;
            Language = XmlLanguage.GetLanguage("zh-CN");
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
            FontSize = 14;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome {
                CaptionHeight = 0, ResizeBorderThickness = new Thickness(5),
                GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
            WindowStartupLocation = WindowStartupLocation.Manual;
            Display screen = Native.Resolve("");
            double w = screen.Work.Width / screen.Scale, h = screen.Work.Height / screen.Scale;
            MinWidth = Math.Min(375, w);
            MinHeight = Math.Min(280, h);
            Width = Math.Min(468, w);
            Height = Math.Min(496, h);
            var anchor = label == IntPtr.Zero ? System.Drawing.Rectangle.Empty : Native.Bounds(label);
            bool atLabel = !anchor.IsEmpty && screen.Bounds.IntersectsWith(anchor);
            int x = atLabel ? anchor.Left : screen.Work.Left + screen.Px(14);
            int bottom = atLabel ? Math.Min(screen.Work.Bottom, anchor.Top) : screen.Work.Bottom;
            var bounds = Placement.MoveTo(new System.Drawing.Point(x, bottom - screen.Px(Height + 10)),
                new System.Drawing.Size(screen.Px(Width), screen.Px(Height)), screen);
            Left = bounds.Left / screen.Scale;
            Top = bounds.Top / screen.Scale;
            SourceInitialized += delegate {
                Native.Place(new WindowInteropHelper(this).Handle, bounds);
            };
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("NextThing.Notes.xaml"))
                panel = (FrameworkElement)XamlReader.Load(stream);
            Content = panel;
            body = Part<TextBox>("Body");
            query = Part<TextBox>("Query");
            results = Part<ListBox>("Results");
            Part<Border>("DragArea").MouseLeftButtonDown += delegate {
                if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove();
            };
            Part<Button>("Pin").Click += delegate {
                Topmost = !Topmost;
                Part<TextBlock>("PinIcon").Text = Topmost ? "\uE77A" : "\uE718";
                Part<Button>("Pin").Background = Topmost ? new SolidColorBrush(Color.FromRgb(198, 230, 217)) : Brushes.Transparent;
                Part<Button>("Pin").ToolTip = Topmost ? "取消置顶" : "置顶记事本";
                FocusField();
            };
            Part<Button>("Dismiss").Click += delegate { Close(); };
            Part<Button>("Notebook").Click += delegate { Reveal(); };
            Part<Button>("Settings").Click += delegate { if (!Editing && Flush()) settings(); };
            Part<Button>("Append").Click += delegate { AppendClipboard(); };
            Part<Button>("Copy").Click += delegate { CopyAll(); };
            Part<Button>("New").Click += delegate { NewNote(); };
            Part<Button>("History").Click += delegate { ShowHistory(); };
            Part<Button>("Back").Click += delegate { Back(); };
            ConfigureMenu();
            save.Tick += delegate { Flush(); };
            body.TextChanged += delegate {
                if (loading) return;
                dirty = true;
                if (!failed) Notice(null);
                UpdateStatus();
                save.Stop();
                save.Start();
            };
            query.TextChanged += delegate { if (Browsing) Search(); };
            results.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                ListBoxItem item = ItemsControl.ContainerFromElement(results, e.OriginalSource as DependencyObject) as ListBoxItem;
                if (item != null) { e.Handled = true; SelectNote(item.Content as Note); }
            };
            PreviewKeyDown += Keys;
            Deactivated += delegate { Flush(); };
            Closing += delegate(object sender, CancelEventArgs e) { if (!Flush()) e.Cancel = true; };
            Closed += delegate { save.Stop(); CancelSearch(); EndPreview(); };
            ContentRendered += delegate { FocusField(); };
            try { LoadNote(store.Latest()); }
            catch (Exception ex)
            {
                if (!NoteStore.IsFileError(ex)) throw;
                LoadNote(new Note());
                Notice("最近的笔记无法读取，已打开空白页。原文件仍保留在笔记目录中。");
            }
        }

        private void ActivateWindow()
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (!IsVisible) Show();
            Activate();
        }

        private void EndPreview()
        {
            if (!Editing) return;
            Editing = false;
            Editor.Suspend();
            if (PreviewEnded != null) PreviewEnded();
        }

        private void SetTab(bool settings)
        {
            Part<Button>("Notebook").Tag = settings ? null : "active";
            Part<Button>("Settings").Tag = settings ? "active" : null;
            Part<Grid>("Writing").Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
            Part<Grid>("EditorHost").Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        }

        internal void ShowEditor(EditorPage page, bool layout)
        {
            if (Browsing) Back();
            if (Editor == null)
            {
                Editor = page;
                Part<Grid>("EditorHost").Children.Add(page.Panel);
                page.Finished += delegate {
                    Reveal();
                    Part<Grid>("EditorHost").Children.Clear();
                    Editor = null;
                };
            }
            Notice(null);
            Editing = true;
            SetTab(true);
            Editor.Resume();
            ActivateWindow();
            if (layout) Editor.OpenLayout(); else Editor.FocusInput();
        }

        internal void Reveal()
        {
            EndPreview();
            SetTab(false);
            ActivateWindow();
            if (Browsing) Back();
            FocusField();
        }

        private void FocusField()
        {
            if (Editing) { Editor.FocusInput(); return; }
            TextBox field = Browsing ? query : body;
            field.Focus();
            Keyboard.Focus(field);
        }

        private void Notice(string message)
        {
            Part<TextBlock>("Message").Text = message ?? "";
            Part<Border>("Notice").Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void UpdateStatus()
        {
            Part<TextBlock>("Date").Text = note.FileName == null ? "新笔记" : note.When;
            Part<TextBlock>("Status").Text = failed ? "未保存" : dirty ? "保存中…" :
                note.FileName == null ? "自动保存" : "已保存";
            Part<TextBlock>("Count").Text = body.Text.Length + " 字符";
            Part<Button>("Copy").IsEnabled = body.Text.Length != 0;
            Part<StackPanel>("Hint").Visibility = body.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void LoadNote(Note next)
        {
            loading = true;
            note = next;
            body.IsUndoEnabled = false;
            body.Text = note.Original;
            body.IsUndoEnabled = true;
            body.CaretIndex = body.Text.Length;
            body.ScrollToEnd();
            dirty = failed = loading = false;
            Notice(null);
            UpdateStatus();
        }

        internal bool Flush()
        {
            save.Stop();
            if (!dirty) return true;
            try
            {
                store.Save(note, body.Text);
                dirty = failed = false;
                Notice(null);
            }
            catch (Exception ex)
            {
                if (!NoteStore.IsFileError(ex)) throw;
                failed = true;
                Notice("保存失败，可能文件已被修改或无法写入。请用「…」另存副本，或先复制全文。");
            }
            UpdateStatus();
            return !failed;
        }

        private void NewNote()
        {
            if (!Flush()) return;
            if (Browsing) Back();
            LoadNote(new Note());
            FocusField();
        }

        private void AppendClipboard()
        {
            string text;
            try { text = Clipboard.GetText(TextDataFormat.UnicodeText); }
            catch (System.Runtime.InteropServices.ExternalException) { Notice("剪贴板正忙，请再试一次。"); return; }
            AppendText(text);
        }

        internal void AppendText(string text)
        {
            if (String.IsNullOrWhiteSpace(text)) { Notice("剪贴板里没有文字，请先复制一段文字。"); return; }
            string old = body.Text;
            string gap = old.Length == 0 || old.EndsWith("\n\r\n") || old.EndsWith("\n\n") ? "" :
                old.EndsWith("\n") ? "\r\n" : "\r\n\r\n";
            body.Select(old.Length, 0);
            body.SelectedText = gap + text;
            body.CaretIndex = body.Text.Length;
            body.ScrollToEnd();
            FocusField();
        }

        private void CopyAll()
        {
            if (body.Text.Length == 0) return;
            try
            {
                Clipboard.SetText(body.Text);
                if (!dirty) Part<TextBlock>("Status").Text = "已复制";
            }
            catch (System.Runtime.InteropServices.ExternalException) { Notice("复制失败，请重试。"); }
            FocusField();
        }

        private void ConfigureMenu()
        {
            Button more = Part<Button>("More");
            ContextMenu menu = new ContextMenu { PlacementTarget = more, Placement = PlacementMode.Top };
            MenuItem folder = new MenuItem { Header = "打开笔记文件夹" };
            folder.Click += delegate {
                try
                {
                    Directory.CreateDirectory(store.Folder);
                    Process.Start(new ProcessStartInfo(store.Folder) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    if (!NoteStore.IsFileError(ex) && !(ex is Win32Exception)) throw;
                    Notice("无法打开笔记文件夹。");
                }
            };
            MenuItem duplicate = new MenuItem { Header = "另存副本" };
            duplicate.Click += delegate {
                Note copy = new Note();
                try { store.Save(copy, body.Text); }
                catch (Exception ex)
                {
                    if (!NoteStore.IsFileError(ex)) throw;
                    Notice("副本写入失败，请先复制全文到其他位置。");
                    return;
                }
                LoadNote(copy);
                FocusField();
            };
            MenuItem remove = new MenuItem { Header = "移到废纸篓…" };
            remove.Click += delegate {
                if (!Flush() || MessageBox.Show(this, "将这篇笔记移到笔记目录的 Trash 文件夹？",
                    "快速记事", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                try { store.Remove(note); LoadNote(new Note()); FocusField(); }
                catch (Exception ex)
                {
                    if (!NoteStore.IsFileError(ex)) throw;
                    Notice("文件已更改或无法移动，笔记仍保留。");
                }
            };
            MenuItem discard = new MenuItem { Header = "放弃未保存的更改…" };
            discard.Click += delegate {
                if (MessageBox.Show(this, "放弃未写入磁盘的更改并关闭记事本？", "快速记事",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                { dirty = false; Close(); }
            };
            menu.Items.Add(folder);
            menu.Items.Add(duplicate);
            menu.Items.Add(remove);
            menu.Items.Add(discard);
            more.Click += delegate {
                duplicate.IsEnabled = !String.IsNullOrWhiteSpace(body.Text);
                remove.IsEnabled = note.FileName != null && !failed;
                discard.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
                menu.IsOpen = true;
            };
        }

        private void ShowHistory()
        {
            if (!Flush()) return;
            if (!Browsing)
            {
                Notice(null);
                query.Clear();
                Part<Grid>("Writing").Visibility = Visibility.Collapsed;
                Part<Grid>("Library").Visibility = Visibility.Visible;
                Search();
            }
            FocusField();
            query.SelectAll();
        }

        private void CancelSearch()
        {
            if (search != null) { search.Cancel(); search.Dispose(); search = null; }
        }

        private void PostResult(CancellationToken token, Action update)
        {
            Dispatcher.BeginInvoke(new Action(delegate {
                if (!token.IsCancellationRequested) update();
            }));
        }

        private async void Search()
        {
            CancelSearch();
            search = new CancellationTokenSource();
            CancellationToken token = search.Token;
            string term = query.Text.Trim();
            Part<TextBlock>("SearchHint").Visibility = query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            results.ItemsSource = null;
            TextBlock total = Part<TextBlock>("Total");
            total.Text = "正在查找…";
            try
            {
                if (term.Length > 0) await Task.Delay(160, token).ConfigureAwait(false);
                int skipped = 0;
                var list = await Task.Run(() => store.Search(term, token, out skipped), token).ConfigureAwait(false);
                PostResult(token, delegate {
                    total.Text = list.Count == 0 ? (term.Length == 0 ? "还没有保存的笔记" : "没有匹配的笔记") :
                        list.Count + " 篇笔记 · 最近修改在前";
                    if (skipped > 0) total.Text += "  ·  " + skipped + " 篇读取失败";
                    results.ItemsSource = list;
                    if (list.Count > 0) { results.SelectedIndex = 0; results.ScrollIntoView(list[0]); }
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!NoteStore.IsFileError(ex)) throw;
                PostResult(token, delegate { total.Text = "无法读取笔记目录。"; });
            }
        }

        private void SelectNote(Note item)
        {
            if (item == null) return;
            try { LoadNote(store.Read(new FileInfo(item.FileName))); Back(); }
            catch (Exception ex)
            {
                if (!NoteStore.IsFileError(ex)) throw;
                Notice("无法读取这篇笔记，请检查文件是否被移动。");
            }
        }

        private void Back()
        {
            CancelSearch();
            results.ItemsSource = null;
            Part<Grid>("Library").Visibility = Visibility.Collapsed;
            Part<Grid>("Writing").Visibility = Visibility.Visible;
            Notice(null);
            FocusField();
        }

        private void Keys(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.ImeProcessed) return;
            ModifierKeys mods = Keyboard.Modifiers;
            if (mods == ModifierKeys.Control && e.Key == Key.D1) Reveal();
            else if (mods == ModifierKeys.Control && e.Key == Key.D2)
                Part<Button>("Settings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else if (Editing) { Editor.Keys(sender, e); return; }
            else if (mods == ModifierKeys.None && e.Key == Key.Escape)
            {
                if (Browsing) Back(); else Close();
            }
            else if (Browsing && mods == ModifierKeys.None && e.Key == Key.Enter &&
                (query.IsKeyboardFocused || results.IsKeyboardFocusWithin)) SelectNote(results.SelectedItem as Note);
            else if (mods == ModifierKeys.Control && e.Key == Key.N) NewNote();
            else if (mods == ModifierKeys.Control && e.Key == Key.F) ShowHistory();
            else if (mods == ModifierKeys.Control && e.Key == Key.S) Flush();
            else if (mods == ModifierKeys.Control && e.Key == Key.Enter) Close();
            else if (!Browsing && mods == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.V) AppendClipboard();
            else return;
            e.Handled = true;
        }
    }
}
