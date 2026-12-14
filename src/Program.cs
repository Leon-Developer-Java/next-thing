using System;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

[assembly: AssemblyTitle("下一件事")]
[assembly: AssemblyDescription("桌面提醒与快速记事")]
[assembly: AssemblyVersion("1.3.2.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace NextThing
{
    internal static class Program
    {
        [STAThread]
        internal static void Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            string key = @"Local\NextThing.49BAABAF." + WindowsIdentity.GetCurrent().User.Value;
            bool primary;
            using (EventWaitHandle edit = new EventWaitHandle(false, EventResetMode.AutoReset, key + ".Edit"))
            using (Mutex singleton = new Mutex(true, key, out primary))
            {
                if (!primary)
                {
                    if (!Array.Exists(args, a => String.Equals(a, LoginStartup.LogonArgument, StringComparison.OrdinalIgnoreCase)))
                        edit.Set();
                    return;
                }
                try
                {
                    // A small transparent label doesn't need a process-wide D3D device.
                    System.Windows.Media.RenderOptions.ProcessRenderMode =
                        System.Windows.Interop.RenderMode.SoftwareOnly;
                    Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "NextThing", "settings.xml");
                    using (TrayApp controller = new TrayApp(app, file))
                    {
                        RegisteredWaitHandle reopen = ThreadPool.RegisterWaitForSingleObject(edit, delegate {
                            if (!app.Dispatcher.HasShutdownStarted)
                                app.Dispatcher.BeginInvoke(new Action(controller.OpenNotes));
                        }, null, Timeout.Infinite, false);
                        try { app.Run(); }
                        finally { reopen.Unregister(null); }
                    }
                }
                finally { singleton.ReleaseMutex(); }
            }
        }
    }

    internal sealed class TrayApp : IDisposable
    {
        private readonly Application app;
        private readonly string path;
        private readonly Forms.NotifyIcon tray;
        private readonly Forms.ContextMenuStrip menu;
        private readonly Forms.ToolStripMenuItem layoutItem, taskbarItem, startupItem;
        private readonly LoginStartup startup;
        private readonly Drawing.Icon icon;
        private readonly OverlayWindow overlay;
        private Preferences saved;
        private NotesWindow notes;
        private bool exiting, refreshQueued;

        internal TrayApp(Application app, string path, LoginStartup loginStartup = null)
        {
            this.app = app;
            this.path = path;
            saved = Preferences.Load(path);
            using (Stream image = Assembly.GetExecutingAssembly().GetManifestResourceStream("NextThing.App.ico"))
                icon = new Drawing.Icon(image, Forms.SystemInformation.SmallIconSize);
            startup = loginStartup ?? new LoginStartup(Registry.CurrentUser, LoginStartup.RunKey, Forms.Application.ExecutablePath);
            menu = new Forms.ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
            menu.Items.Add("快速记事", null, delegate { OpenNotes(); });
            menu.Items.Add("⚙ 提醒设置…", null, delegate { OpenEditor(false); });
            layoutItem = (Forms.ToolStripMenuItem)menu.Items.Add("调整位置与大小…", null, delegate { OpenEditor(true); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            taskbarItem = (Forms.ToolStripMenuItem)menu.Items.Add("显示在任务栏左侧", null, delegate { ToggleTaskbar(); });
            startupItem = (Forms.ToolStripMenuItem)menu.Items.Add("开机自启动", null, delegate { UpdateStartupItem(true); });
            menu.Opening += delegate {
                taskbarItem.Checked = saved.TaskbarLeft;
                layoutItem.Enabled = !saved.TaskbarLeft;
                UpdateStartupItem(false);
            };
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { Exit(); });
            tray = new Forms.NotifyIcon {
                Icon = icon, Text = "下一件事 · 单击快速记事，点齿轮编辑提醒", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) {
                if (e.Button == Forms.MouseButtons.Left) OpenNotes();
            };
            overlay = new OverlayWindow(saved);
            overlay.LabelClicked += OpenNotes;
            overlay.Start();
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            SystemEvents.UserPreferenceChanged += PreferenceChanged;
            SystemEvents.SessionSwitch += SessionChanged;
            SystemEvents.PowerModeChanged += PowerChanged;
            app.SessionEnding += SessionEnding;
        }

        internal void OpenNotes()
        {
            if (exiting || app.Dispatcher.HasShutdownStarted) return;
            EnsureNotebook();
            notes.Reveal();
        }

        private void EnsureNotebook()
        {
            if (notes == null)
            {
                notes = new NotesWindow(Path.Combine(Path.GetDirectoryName(path), "Notes"),
                    delegate { OpenEditor(false); }, saved.TaskbarLeft ? overlay.DisplayHandle : IntPtr.Zero);
                notes.PreviewEnded += delegate {
                    if (!exiting && !app.Dispatcher.HasShutdownStarted) overlay.Apply(saved, false);
                };
                notes.Closed += delegate { notes = null; };
            }
        }

        private void SessionEnding(object sender, SessionEndingCancelEventArgs e)
        {
            if (notes != null && !notes.Flush()) e.Cancel = true;
        }

        private static bool SettingError(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException;
        }
        private void UpdateStartupItem(bool toggle)
        {
            try
            {
                LoginRegistration registration = startup.Read();
                if (toggle)
                {
                    startup.SetEnabled(registration != LoginRegistration.On);
                    registration = startup.Read();
                }
                bool moved = registration == LoginRegistration.OtherLocation;
                startupItem.Text = moved ? "开机自启动（改用当前位置）" : "开机自启动";
                startupItem.CheckState = moved ? Forms.CheckState.Indeterminate :
                    (registration == LoginRegistration.On ? Forms.CheckState.Checked : Forms.CheckState.Unchecked);
                startupItem.Enabled = true;
            }
            catch (Exception ex)
            {
                if (!SettingError(ex)) throw;
                startupItem.CheckState = Forms.CheckState.Indeterminate;
                startupItem.Text = "开机自启动（设置不可用）";
                startupItem.Enabled = false;
                if (toggle) Forms.MessageBox.Show("无法更新开机自启动设置。\n" + ex.Message, "下一件事");
            }
        }
        private void ToggleTaskbar()
        {
            Preferences next = saved.Copy();
            next.TaskbarLeft = !next.TaskbarLeft;
            try { next.Save(path); }
            catch (Exception ex)
            {
                if (!SettingError(ex)) throw;
                Forms.MessageBox.Show("无法保存显示位置。\n" + ex.Message, "下一件事");
                return;
            }
            saved = next;
            taskbarItem.Checked = saved.TaskbarLeft;
            layoutItem.Enabled = !saved.TaskbarLeft;
            if (notes != null && notes.Editor != null) notes.Editor.SetTaskbarMode(saved.TaskbarLeft);
            if (notes == null || !notes.Editing) overlay.Apply(saved, false);
        }

        internal void OpenEditor(bool layout)
        {
            if (exiting || app.Dispatcher.HasShutdownStarted) return;
            EnsureNotebook();
            if (!notes.Flush()) { notes.Reveal(); return; }
            notes.ShowEditor(notes.Editor ?? new EditorPage(saved.Copy(), overlay, delegate(Preferences next) {
                next.Save(path);
                saved = next;
            }, layout), layout);
        }
        private void DisplayChanged(object sender, EventArgs e) { QueueRefresh(); }
        private void SessionChanged(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionUnlock) QueueRefresh();
        }
        private void PowerChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) QueueRefresh();
        }
        private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.Desktop || e.Category == UserPreferenceCategory.General ||
                e.Category == UserPreferenceCategory.Window) QueueRefresh();
        }
        private void QueueRefresh()
        {
            if (app.Dispatcher.HasShutdownStarted) return;
            app.Dispatcher.BeginInvoke(new Action(delegate {
                if (exiting || refreshQueued) return;
                refreshQueued = true;
                app.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                    refreshQueued = false;
                    if (!exiting) overlay.RefreshPlacement();
                }));
            }));
        }
        private void Exit()
        {
            if (notes != null && !notes.Flush()) return;
            exiting = true;
            tray.Visible = false;
            app.Shutdown();
        }
        public void Dispose()
        {
            exiting = true;
            app.SessionEnding -= SessionEnding;
            SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            SystemEvents.UserPreferenceChanged -= PreferenceChanged;
            SystemEvents.SessionSwitch -= SessionChanged;
            SystemEvents.PowerModeChanged -= PowerChanged;
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
        }
    }
}
