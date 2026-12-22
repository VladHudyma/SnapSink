using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace SnapSink
{
    public partial class App : Application
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        EventWaitHandle showSignal;
        Engine engine;
        MainWindow window;
        ReminderWindow reminder;
        Forms.NotifyIcon tray;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var at = Array.IndexOf(e.Args, "--data");
            var dataDir = at >= 0 && at + 1 < e.Args.Length ? e.Args[at + 1]
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapSink");

            // One copy per data folder: two would overwrite each other's list.
            var id = Path.GetFullPath(dataDir).TrimEnd('\\').ToUpperInvariant().GetHashCode();
            showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "SnapSink.Show." + id, out var first);
            if (!first) { showSignal.Set(); Shutdown(); return; } // already running: ask that copy to show itself
            ThreadPool.RegisterWaitForSingleObject(showSignal, (_, __) => Dispatcher.InvokeAsync(ShowMain), null, -1, false);

            engine = new Engine(dataDir);
            var damaged = engine.Load();
            L.Use(engine.State.Language);
            ApplyTheme();
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;

            window = new MainWindow(engine);
            MainWindow = window;
            window.Closing += (_, c) => { c.Cancel = true; HideToTray(); };
            CreateTray();
            engine.Start();
            if (Autostart) Autostart = true; // the exe may have moved since

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            timer.Tick += (_, __) => CheckReminders();
            timer.Start();

            if (!e.Args.Contains("--tray")) ShowMain();
            if (damaged != null) MessageBox.Show(L.T("BadData", damaged), "SnapSink");
            CheckReminders();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
            tray?.Dispose();
            engine?.Dispose();
            base.OnExit(e);
        }

        // ---------- windows ----------

        void ShowMain()
        {
            engine.DropMissing();
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        void HideToTray()
        {
            window.Hide();
            if (engine.State.TrayHintShown) return;
            engine.State.TrayHintShown = true;
            engine.Save();
            tray.ShowBalloonTip(4000, "SnapSink", L.T("TrayHint"), Forms.ToolTipIcon.None);
        }

        void CreateTray()
        {
            using (var s = GetResourceStream(new Uri("Assets/app.ico", UriKind.Relative)).Stream)
                tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize), Text = "SnapSink", Visible = true };
            tray.MouseUp += (_, m) =>
            {
                if (m.Button == Forms.MouseButtons.Left) ShowMain();
                else if (m.Button == Forms.MouseButtons.Right) ShowTrayMenu();
            };
        }

        void ShowTrayMenu()
        {
            var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
            void Item(string text, Action run)
            {
                var i = new MenuItem { Header = text };
                i.Click += (_, __) => run();
                menu.Items.Add(i);
            }
            Item(L.T("Show"), ShowMain);
            Item(L.T("Settings"), () => { ShowMain(); window.ShowSettings(true); });
            Item(L.T("Quit"), Shutdown);
            menu.IsOpen = true;
            // Without the foreground the menu would not close on a click elsewhere.
            if (PresentationSource.FromVisual(menu) is HwndSource h) Native.SetForegroundWindow(h.Handle);
        }

        // ---------- reminders ----------

        void CheckReminders()
        {
            foreach (var s in engine.Shots) s.Raise(nameof(Shot.DueText), nameof(Shot.IsDue));
            if (reminder != null || Native.UserIsBusy()) return;
            // An ignored reminder comes back in a day, not every 20 seconds.
            var due = engine.Shots.Where(s => s.IsDue && !(s.RemindedAt > DateTime.Now.AddDays(-1))).ToList();
            if (due.Count == 0) return;
            foreach (var s in due) s.RemindedAt = DateTime.Now;
            engine.Save();

            reminder = new ReminderWindow(due);
            reminder.Closed += (_, __) =>
            {
                var r = reminder;
                reminder = null;
                if (r.Snooze != null) engine.SetDue(due.Where(engine.Shots.Contains), r.Snooze);
                else if (r.SortNow) { ShowMain(); window.ShowFirstDue(); }
            };
            reminder.Show();
        }

        // ---------- system ----------

        public static bool Autostart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("SnapSink") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue("SnapSink", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --tray");
                    else k.DeleteValue("SnapSink", false);
            }
        }

        public void SetLanguage(string lang)
        {
            if (engine.State.Language == lang) return;
            engine.State.Language = lang;
            L.Use(lang);
            foreach (var c in engine.State.Categories) c.Raise(nameof(Category.Name), nameof(Category.Folder));
            foreach (var s in engine.Shots) s.Raise(nameof(Shot.DueText), nameof(Shot.Snippet));
            window.Relabel();
            engine.Save();
        }

        void OnPreferenceChanged(object s, UserPreferenceChangedEventArgs e) => Dispatcher.InvokeAsync(ApplyTheme);

        void ApplyTheme()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                var dark = k?.GetValue("AppsUseLightTheme") is int light && light == 0;
                void Set(string key, string onLight, string onDark)
                {
                    var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? onDark : onLight));
                    b.Freeze();
                    Resources[key] = b;
                }
                Set("Back", "#F4F6F7", "#16181A");
                Set("Surface", "#FFFFFF", "#1F2225");
                Set("Fill", "#E9EDEF", "#2B2F33");
                Set("Track", "#B9C1C6", "#4A5157");
                Set("Line", "#DDE2E5", "#30353A");
                Set("Ink", "#15191C", "#ECEFF1");
                Set("InkSoft", "#5C666D", "#A0A9AF");
                Set("Accent", "#0B6A70", "#58BDBB");
                Set("OnAccent", "#FFFFFF", "#0C1717");
            }
        }
    }
}
