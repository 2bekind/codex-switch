// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

[assembly: AssemblyVersion("1.15.1.0")]
[assembly: AssemblyFileVersion("1.15.1.0")]
[assembly: AssemblyMetadata("ThirdPartyNotices", "coolicons by Kryston Schwarze. https://github.com/krystonschwarze/coolicons CC BY 4.0 https://creativecommons.org/licenses/by/4.0/ Adapted to WPF; colors, sizes and badge fill adjusted.")]

namespace CodexSwitch
{
    public sealed class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (LiveSwitch.Handle(args)) return;
            if (UpdateInstaller.Handle(args)) return;
            if (Standalone.Ensure(args)) return;
            WindowsNotifications.ConfigureProcess();
            Language.Initialize();
            if (args.Length == 1 && args[0] == "--exit") { TrayHost.Signal("Exit"); return; }
#if DIAGNOSTICS
            if (args.Length == 2 && args[0] == "--test-notification")
            {
                var service = new WindowsNotifications();
                var notice = new Notice { Id = "test:" + Guid.NewGuid().ToString("N"), Body = Language.Text("Уведомления о лимитах и подписке включены."), CreatedAt = DateTimeOffset.UtcNow.ToString("o") };
                bool sent = service.Show(notice);
                bool found = false;
                for (int i = 0; i < 10 && sent && !found; i++) { Thread.Sleep(300); found = service.InHistory(notice); }
                File.WriteAllText(args[1], Identity.Json.Serialize(new { sent = sent, inHistory = found, setting = service.Setting }), Encoding.UTF8);
                return;
            }
#endif
#if DIAGNOSTICS
            if (args.Length == 3 && args[0] == "--preview-reset") Language.Set("ru", false);
#endif
            var app = new Application();
            var window = LoadWindow();
#if DIAGNOSTICS
            if (args.Length == 2 && args[0] == "--mind-test")
            {
                var drawer = new ActivityDrawer(window);
                window.Loaded += async (s,e) => await drawer.TestMind(args[1]);
                app.Run(window);
                return;
            }
#endif
            window.ContentRendered += (s, e) => UpdateInstaller.Acknowledge(args);
#if DIAGNOSTICS
            if (args.Length == 2 && args[0] == "--verify-runtime")
            {
                VerifyRuntime(app, window, args[1]);
                return;
            }
#endif
            // Layered WPF windows already provide transparent rounded corners.

#if DIAGNOSTICS
            if (args.Length == 3 && args[0] == "--preview-reset")
            {
                Theme.Set(window, args[2] == "light", false, false);
                ((TextBlock)window.FindName("ResetTime")).Text = "Сегодня в 12:00";
                ((Border)window.FindName("ResetPin")).Visibility = Visibility.Visible;
                Preview(window, args[1]);
                return;
            }
            if (args.Length == 2 && args[0] == "--render-preview")
            {
                Preview(window, args[1]);
                return;
            }
#endif
            bool first;
            using (var mutex = new Mutex(true, "Local\\CodexSwitch-" + System.Security.Principal.WindowsIdentity.GetCurrent().User.Value, out first))
            {
                if (!first)
                {
                    if (args.Contains("--autostart")) return;
                    if (TrayHost.Signal("Open")) return;
                    foreach (var p in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName))
                        using (p) if (p.Id != Process.GetCurrentProcess().Id && p.MainWindowHandle != IntPtr.Zero) { ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); break; }
                    return;
                }
                var controller = new Controller(window);
                app.DispatcherUnhandledException += (s, e) => { e.Handled = true; controller.Report(e.Exception); };
                app.SessionEnding += (s, e) => controller.SystemShutdown();
                using (var tray = new TrayHost(window, controller.RequestExit))
                {
                    if (args.Contains("--autostart") && Preferences.Load().HiddenStartup)
                    {
                        window.ShowActivated = false; window.ShowInTaskbar = false;
                        app.MainWindow = window;
                        window.Loaded += (s, e) => window.Hide();
                        window.Show(); window.Hide();
                        app.Run();
                    }
                    else app.Run(window);
                }
                LocalFiles.FlushSettings(600);
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr handle, int command);
        internal static Window LoadWindow()
        {
            MindRuntime.Register();
            Window window;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml")) window = (Window)XamlReader.Load(stream);
            Localizer.Attach(window);
            Theme.Attach(window);
            MouseButtonEventHandler dragWindow = (s, e) =>
            {
                if (e.ClickCount == 1 && e.LeftButton == MouseButtonState.Pressed) window.DragMove();
                e.Handled = true;
            };
            ((Grid)window.FindName("TitleBar")).MouseLeftButtonDown += dragWindow;
            ((Grid)window.FindName("ActivityTitleBar")).MouseLeftButtonDown += dragWindow;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon.png"))
            {
                var icon = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                icon.Freeze(); window.Icon = icon;
                ((Image)window.FindName("AppLogo")).Source = icon;
            }
            window.StateChanged += (s, e) => { if (window.WindowState == WindowState.Maximized) window.WindowState = WindowState.Normal; };
            window.SourceInitialized += (s, e) => System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(window).Handle).AddHook((IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) => { if ((message == 0x112 && (wParam.ToInt64() & 0xFFF0) == 0xF030) || message == 0xA3) handled = true; return IntPtr.Zero; });
            window.SourceInitialized += (s, e) => WindowsNotifications.ConfigureWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle);
            return window;
        }
#if DIAGNOSTICS
        static void Preview(Window window, string output)
        {
            var list = (ItemsControl)window.FindName("Accounts");
            Controller.ApplyAccountView(window, Environment.GetEnvironmentVariable("SWITCH_PREVIEW_VIEW"));
            list.ItemsSource = new[] {
                new Account { Label = Language.Text("Личный"), Note = Language.Text("Для своих проектов"), Email = "personal@example.com", Plan = "pro", Active = true, SubscriptionUntil = DateTimeOffset.UtcNow.AddDays(12).ToString("o"), UsageCheckedAt = DateTimeOffset.UtcNow.ToString("o"), Limits = new System.Collections.Generic.List<UsageWindow> { new UsageWindow { UsedPercent = 24, WindowSeconds = 18000, ResetAt = DateTimeOffset.UtcNow.AddHours(2).AddMinutes(40).ToUnixTimeSeconds() }, new UsageWindow { UsedPercent = 61, WindowSeconds = 604800, ResetAt = DateTimeOffset.UtcNow.AddDays(3).AddHours(7).ToUnixTimeSeconds() } } },
                new Account { Label = Language.Text("Рабочий"), Note = Language.Text("Задачи и рабочие чаты"), Email = "work@example.com", Plan = "plus", SubscriptionUntil = DateTimeOffset.UtcNow.AddDays(31).ToString("o"), UsageCheckedAt = DateTimeOffset.UtcNow.ToString("o"), Limits = new System.Collections.Generic.List<UsageWindow> { new UsageWindow { UsedPercent = 5, WindowSeconds = 18000, ResetAt = DateTimeOffset.UtcNow.AddHours(4).ToUnixTimeSeconds() }, new UsageWindow { UsedPercent = 40, WindowSeconds = 604800, ResetAt = DateTimeOffset.UtcNow.AddDays(6).ToUnixTimeSeconds() } } }
            };
            ((TextBlock)window.FindName("Empty")).Visibility = Visibility.Collapsed;
            ((Border)window.FindName("EmptyPanel")).Visibility = Visibility.Collapsed;
            ((TextBlock)window.FindName("AccountCount")).Text = Language.Accounts(2);
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(window.Width, window.Height)); content.Arrange(new Rect(0, 0, window.Width, window.Height)); content.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(output)) encoder.Save(file);
            window.Close();
        }
        static int CountVisuals(DependencyObject root, Func<DependencyObject, bool> match)
        {
            int count = match(root) ? 1 : 0;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) count += CountVisuals(VisualTreeHelper.GetChild(root, i), match);
            return count;
        }
        static void VerifyRuntime(Application app, Window window, string output)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -10000; window.ShowInTaskbar = false;
            var controller = new Controller(window);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            var started = DateTime.UtcNow;
            bool refreshed = false;
            timer.Tick += (s, e) =>
            {
                if (DateTime.UtcNow - started < TimeSpan.FromSeconds(45) && (!((Button)window.FindName("Add")).IsEnabled || !((Button)window.FindName("Refresh")).IsEnabled)) return;
                if (!refreshed && DateTime.UtcNow - started < TimeSpan.FromSeconds(40)) { refreshed = true; ((Button)window.FindName("Refresh")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); return; }
                timer.Stop();
                var accounts = ((ItemsControl)window.FindName("Accounts")).ItemsSource.Cast<Account>().ToArray();
                var report = new { accountCount = accounts.Length, accountsWithUsage = accounts.Count(a => a.Limits != null && a.Limits.Count > 0 && String.IsNullOrEmpty(a.UsageError)), usageWindowCount = accounts.Sum(a => a.Limits == null ? 0 : a.Limits.Count), freshAvatars = accounts.Count(a => { DateTimeOffset stamp; return DateTimeOffset.TryParse(a.ProfileCheckedAt, out stamp) && stamp.UtcDateTime >= started; }), renderedMeters = CountVisuals((DependencyObject)window.Content, x => x is MeterBar), visibleScrollBars = CountVisuals((DependencyObject)window.Content, x => x is System.Windows.Controls.Primitives.ScrollBar && ((UIElement)x).IsVisible), tls = System.Net.ServicePointManager.SecurityProtocol.ToString(), width = window.ActualWidth, height = window.ActualHeight };
                File.WriteAllText(output, Identity.Json.Serialize(report), Encoding.UTF8);
                controller.RequestExit();
            };
            window.ContentRendered += (s, e) => timer.Start();
            app.Run(window);
        }
#endif
    }

    public sealed partial class Controller
    {
        readonly Window window;
        readonly AvatarViewer avatarViewer;
        readonly Preferences preferences;
        readonly Func<byte[], CancellationToken, Task<UsageSnapshot>> readUsage;
        readonly IRuntime autoRuntime;
        readonly IAuthVerifier autoVerifier;
        readonly DispatcherTimer autoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly SettingsView settingsView;
        readonly AppUpdates updates;
        Feedback feedback = null;
        bool Reviewing { get { return feedback != null && feedback.Opened; } }
        readonly DispatcherTimer timer;
        readonly SmoothScroll scroll;
        readonly CancellationTokenSource profileStop = new CancellationTokenSource();
        readonly ProfileService profiles = new ProfileService();
        readonly WindowsNotifications notifications = new WindowsNotifications();
        DateTimeOffset notificationAttempt;
        bool profileRefreshing;
        bool usageRefreshing, forceRefresh;
        DateTimeOffset usageAttempt;
        Vault vault;
        Installation installation;
        bool busy;
        bool loading = true;
        bool loginActive;
        bool closing;
        bool exitRequested;
        bool systemClosing;
        string loginUrl;
        string lastStamp;
        string modal;
        Account selection;
        CancellationTokenSource loginCancellation;
        Process loginProcess;
        TaskCompletionSource<bool> decision;
        T Find<T>(string name) where T : class { return window.FindName(name) as T; }
        Button Button(string name) { return Find<Button>(name); }
        TextBlock Text(string name) { return Find<TextBlock>(name); }

        public Controller(Window window) : this(window, Preferences.Load(), null, null, null) { }

        Controller(Window window, Preferences prefs, Func<byte[], CancellationToken, Task<UsageSnapshot>> usage, IRuntime runtime, IAuthVerifier verifier)
        {
            this.window = window;
            preferences = prefs;
            ApplyAccountView(window, preferences.AccountView);
            AccountTransition transition = null;
            Button("AccountView").Click += (s, e) =>
            {
                preferences.AccountView = NextView(preferences.AccountView);
                if (transition != null) transition.Finish();
                window.UpdateLayout();
                transition = new AccountTransition(window, preferences.AccountView);
                transition.Start();
                try { preferences.Save(); } catch (Exception ex) { Report(ex); }
            };
            readUsage = usage ?? profiles.ReadUsage;
            autoRuntime = runtime;
            autoVerifier = verifier;
            autoTimer.Tick += async (s, e) => await Monitor();
            var activity = new ActivityDrawer(window,preferences);
            avatarViewer = new AvatarViewer(window);
            settingsView = new SettingsView(window, preferences, Button("Restore"), Button("DataFolder"), Report);
            settingsView.AutoChanged = enabled =>
            {
                if (enabled && !preferences.AutoWarned)
                    settingsView.Close(() => Open("auto", Language.Text("Автосмена"), Language.Text("Автоматический перезапуск Codex может прервать выполняемые задачи."), Language.Text("Включить")));
                else SetAuto(enabled);
            };
            updates = new AppUpdates(window, () => !busy && !loading && modal == null && !settingsView.IsOpen && !avatarViewer.IsOpen && !Theme.IsAnimating(window) && !Reviewing, RequestExit);
#if !PRIVATE && !DIAGNOSTICS && !MONITOR
            feedback = new Feedback(window, preferences, () => !busy && !loading && modal == null && !settingsView.IsOpen && !avatarViewer.IsOpen && !updates.IsOpen && !activity.IsOpen && !Theme.IsAnimating(window));
#endif
            window.Closed += (s, e) => updates.Dispose();
            Button("Settings").Click += (s, e) => { if (!busy && modal == null) settingsView.Open(); };
            Button("LanguageToggle").Click += (s, e) => { try { Localizer.Toggle(window); } catch (Exception ex) { Report(ex); } };
            Language.Changed += RefreshLanguage;
            window.Closed += (s, e) => Language.Changed -= RefreshLanguage;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            sendReset = (notice, expires) => notifications.Show(notice, expires);
            Button("ResetSource").Click += (s, e) =>
            {
                if (announcement == null) return;
                try { Process.Start(new ProcessStartInfo(announcement.Url) { UseShellExecute = true }); }
                catch (Exception ex) { Report(ex); }
            };
            Button("ResetHide").Click += (s, e) =>
            {
                if (announcement == null) return;
                preferences.HiddenReset = HideKey(DateTimeOffset.Now);
                Find<Border>("ResetPin").Visibility = Visibility.Collapsed;
                try { preferences.Save(); } catch (Exception ex) { Report(ex); }
            };
            scroll = new SmoothScroll(window, Find<ScrollViewer>("AccountScroll"));
            timer.Tick += async (s, e) => { CheckAnnouncements(); Sync(false); if (vault != null) foreach (var account in vault.Accounts) account.Notify(); FlushNotifications(false); await RefreshUsage(false); };
            Button("OriginalCredit").Click += (s, e) => { try { Process.Start(new ProcessStartInfo("https://github.com/2bekind/codex-switch") { UseShellExecute = true }); } catch (Exception ex) { Report(ex); } };
            Button("Minimize").Click += (s, e) => window.WindowState = WindowState.Minimized;
            Button("Close").Click += (s, e) => window.Close();
            Button("Add").Click += async (s, e) => await Add();
            Button("Refresh").Click += async (s, e) => { if (installation == null) await Initialize(); else { Sync(true); await Task.WhenAll(RefreshProfiles(true), RefreshUsage(true)); } };
            window.AddHandler(PrivateEmail.PrivacyChangedEvent, new RoutedEventHandler((s, e) => { if (vault != null) try { vault.SaveIndex(); } catch (Exception ex) { Report(ex); } }));
            Button("Restore").Click += async (s, e) => await Restore();
            Button("DataFolder").Click += (s, e) => { if (vault != null) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + vault.Root + "\"") { UseShellExecute = true }); };
            Button("DialogAccept").Click += (s, e) => Accept();
            Button("DialogCancel").Click += (s, e) => Cancel();
            Button("LoginLink").Click += (s, e) => { if (loginUrl != null) Process.Start(new ProcessStartInfo(loginUrl) { UseShellExecute = true }); };
            window.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(async (s, e) =>
            {
                var button = e.OriginalSource as Button;
                var account = button == null ? null : button.DataContext as Account;
                if (account == null || busy || loading) return;
                switch (button.Tag as string)
                {
                    case "avatar": if (modal == null && account.HasAvatar) avatarViewer.Open(button, account.AvatarPath); break;
                    case "switch": await Select(account); break;
                    case "note":
                    case "rename": selection = account; Open("rename", Language.Text("Аккаунт"), "", Language.Text("Сохранить")); Text("NameLabel").Visibility = Visibility.Visible; Find<TextBox>("NameInput").Text = account.Label; Find<TextBox>("NameInput").Visibility = Visibility.Visible; Text("NoteLabel").Visibility = Visibility.Visible; Find<TextBox>("NoteInput").Visibility = Visibility.Visible; Find<TextBox>("NoteInput").Text = account.Note ?? ""; if ((string)button.Tag == "note") Find<TextBox>("NoteInput").Focus(); else { Find<TextBox>("NameInput").Focus(); Find<TextBox>("NameInput").SelectAll(); } break;
                    case "remove": selection = account; Open("remove", Language.Text("Убрать из списка?"), Language.Text("Текущий вход Codex не изменится. Чтобы вернуть аккаунт в список, понадобится войти снова."), Language.Text("Убрать")); break;
                }
            }));
            window.PreviewKeyDown += async (s, e) =>
            {
                if (Reviewing) return;
                if (updates.IsOpen) return;
                if (settingsView.IsOpen) { if (e.Key == Key.Escape) { settingsView.Close(); e.Handled = true; } return; }
                if (avatarViewer.IsOpen) { if (e.Key == Key.Escape) avatarViewer.Close(false); e.Handled = true; return; }
                if (activity.IsOpen && modal == null) { if (e.Key == Key.Escape) { activity.Escape(); e.Handled = true; } else if (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Control) { activity.Refresh(); e.Handled = true; } return; }
                if (e.Key == Key.Escape && modal != null) { Cancel(); e.Handled = true; }
                else if (e.Key == Key.Enter && modal == "rename" && e.OriginalSource != Find<TextBox>("NoteInput")) { Accept(); e.Handled = true; }
                else if (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Control && modal == null && !busy) { if (installation == null) await Initialize(); else { Sync(true); await Task.WhenAll(RefreshProfiles(true), RefreshUsage(true)); } e.Handled = true; }
            };
            window.Closing += OnClosing;
            window.Loaded += async (s, e) => await Initialize();
            Enable();
        }

        async Task Initialize()
        {
            if (busy) return;
            loading = true; Enable();
            try
            {
                var codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (String.IsNullOrWhiteSpace(codexHome)) codexHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
                if (!Path.IsPathRooted(codexHome)) throw new InvalidOperationException(Language.Text("CODEX_HOME должен содержать полный путь к папке Codex."));
                var config = Path.Combine(codexHome, "config.toml");
                if (File.Exists(config) && System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(config), @"(?m)^\s*cli_auth_credentials_store\s*=\s*[""'](?:keyring|auto|ephemeral)[""']"))
                    throw new InvalidOperationException(Language.Text("Codex настроен на другое хранилище входов. Эта версия переключает только локальный auth.json; настройка Codex не изменена."));
                vault = new Vault(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexSwitch"), Path.Combine(codexHome, "auth.json"));
                try { notifications.Register(); } catch (Exception ex) { vault.Checkpoint("notifications_registration_error_" + ex.GetType().Name); }
                SyncCore(false);
                vault.ReadSavedDetails();
                if (vault.Accounts.Count == 0 && File.Exists(vault.AuthPath)) vault.Capture(true);
                SyncCore(true);
                installation = await Installation.Find();
                installation.Trace = vault.Checkpoint;
                
                timer.Start();
                CheckAnnouncements();
                if (preferences.AutoSwitch) autoTimer.Start();
            }
            catch (Exception ex) { Report(ex); }
            finally { loading = false; Enable(); }
            if (vault != null && installation != null) await Task.WhenAll(RefreshProfiles(false), RefreshUsage(true));
        }
        readonly AutoPolicy auto = new AutoPolicy();
        CancellationTokenSource probing, enabling;
        bool monitoring, refreshOnEnable;
        string observed;

        void CancelAuto()
        {
            auto.Reset(false, DateTimeOffset.UtcNow);
            if (probing != null) probing.Cancel();
            if (enabling != null) enabling.Cancel();
            refreshOnEnable = false;
        }
        async void SetAuto(bool enabled)
        {
            CancelAuto();
            autoTimer.Stop();
            preferences.AutoSwitch = enabled;
            preferences.AutoWarned |= enabled;
            try { preferences.Save(); }
            catch (Exception ex) { preferences.AutoSwitch = false; Report(ex); return; }
            if (!enabled) return;
            autoTimer.Start();
            auto.Reset(true, DateTimeOffset.UtcNow);
            observed = null;
            refreshOnEnable = true;
            await Monitor();
        }
        readonly RecentUsage recentUsage = new RecentUsage();
        void ApplyUsage(Account account, byte[] credentials, UsageSnapshot usage)
        {
            var identity = Identity.Read(credentials);
            if (identity.Id != account.Id) return;
            recentUsage.Remember(credentials);
            if (Account.IsBusiness(identity.Plan) &&
                (String.IsNullOrWhiteSpace(usage.Plan) || String.Equals(usage.Plan, "free", StringComparison.OrdinalIgnoreCase)))
                usage.Plan = identity.Plan;
            if (Account.IsBusiness(usage.Plan)) account.SubscriptionUntil = Account.IsBusiness(identity.Plan) ? identity.SubscriptionUntil : null;
            NotificationPolicy.Observe(account, usage, DateTimeOffset.UtcNow);
            account.Limits = usage.Windows;
            account.AvailableResets = usage.AvailableResets;
            account.UsageCheckedAt = DateTimeOffset.UtcNow.ToString("o");
            account.UsageError = usage.Windows.Count == 0 ? Language.Text("Нет данных") : null;
            if (!String.IsNullOrWhiteSpace(usage.Plan)) account.Plan = usage.Plan;
            account.Notify(); vault.SaveIndex();
            FlushNotifications(true);
            vault.Checkpoint("usage_updated_" + usage.Windows.Count + "_windows");
            if (preferences.AutoSwitch) auto.Samples[account.Id] = AutoReading.Read(account, usage, DateTimeOffset.UtcNow);
        }
        async Task VerifyUsage(byte[] credentials)
        {
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            {
                try
                {
                    if (await readUsage(credentials, timeout.Token) == null)
                        throw new InvalidOperationException(Language.Text("Нет данных"));
                }
                catch (InvalidOperationException ex)
                {
                    if (ex.Message == Language.Text("Войди снова")) throw new SignInRequiredException();
                    throw;
                }
                catch (UsageThrottle ex) { auto.Throttled = DateTimeOffset.UtcNow + ex.Delay; throw; }
                catch (OperationCanceledException) { throw new InvalidOperationException(Language.Text("Нет связи")); }
            }
        }
        string renewingId;
        Task renewal;
        readonly System.Collections.Generic.Dictionary<string,DateTimeOffset> retryLogin =
            new System.Collections.Generic.Dictionary<string,DateTimeOffset>();

        async Task Renew(Account account, byte[] original)
        {
            var id = account.Id;
            var verifier = autoVerifier ?? new OfficialAuthVerifier(installation.Cli, vault.Root);
            byte[] updated = null, current = null;
            try
            {
                updated = await verifier.Verify(original);
                if (Identity.Read(updated).Id != id || !vault.Accounts.Contains(account)) return;
                // The user or Desktop may have changed credentials while the network request was pending.
                bool active = vault.CurrentId() == id;
                current = active ? LocalFiles.ReadBytes(vault.AuthPath) : vault.Load(id);
                if (!current.SequenceEqual(original) || original.SequenceEqual(updated)) return;
                if (active) Vault.AtomicWrite(vault.AuthPath, updated);
                vault.Save(updated, null);
                vault.Checkpoint("auth_silently_renewed");
            }
            catch (SignInRequiredException)
            {
                retryLogin[id] = DateTimeOffset.UtcNow.AddMinutes(30);
                throw;
            }
            finally
            {
                if (updated != null) Array.Clear(updated,0,updated.Length);
                if (current != null) Array.Clear(current,0,current.Length);
            }
        }

        async Task CheckUsage(Account account, CancellationToken token)
        {
            var id = account.Id;
            for (int attempt=0; attempt<2; attempt++)
            {
                token.ThrowIfCancellationRequested();
                if (!vault.Accounts.Contains(account)) return;
                byte[] data = vault.CurrentId() == id ? LocalFiles.ReadBytes(vault.AuthPath) : vault.Load(id);
                try
                {
                    if (Identity.Read(data).Id != id) throw new InvalidOperationException();
                    UsageSnapshot usage = null;
                    DateTimeOffset retry;
                    bool allowed = !retryLogin.TryGetValue(id,out retry) || retry <= DateTimeOffset.UtcNow;
                    if (attempt != 0 || !allowed || !OfficialAuthVerifier.Expiring(data, DateTimeOffset.UtcNow.AddMinutes(10)))
                    {
                        try { usage = await readUsage(data, token); }
                        catch (InvalidOperationException ex)
                        {
                            if (ex.Message == Language.Text("Войди снова")) recentUsage.Forget(data);
                            if (attempt != 0 || !allowed || ex.Message != Language.Text("Войди снова")) throw;
                        }
                        if (usage != null)
                        {
                            retryLogin.Remove(id);
                            if (!token.IsCancellationRequested && vault.Accounts.Contains(account) && !busy)
                                ApplyUsage(account,data,usage);
                            return;
                        }
                    }
                    token.ThrowIfCancellationRequested();
                    if (busy || !vault.Accounts.Contains(account) || attempt != 0 || installation == null) return;
                    if (renewal == null)
                    {
                        retryLogin[id] = DateTimeOffset.UtcNow.AddMinutes(2);
                        renewingId = id;
                        renewal = Renew(account,data);
                        try { await renewal; } finally { renewal = null; renewingId = null; }
                    }
                    else await renewal;
                }
                finally { Array.Clear(data,0,data.Length); }
            }
        }

        async Task<AutoReading> Probe(Account account, CancellationToken token)
        {
            auto.Samples.Remove(account.Id);
            try
            {
                await CheckUsage(account, token);
                AutoReading sample;
                return auto.Samples.TryGetValue(account.Id, out sample) ? sample : null;
            }
            catch (UsageThrottle ex) { auto.Throttled = DateTimeOffset.UtcNow + ex.Delay; }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                {
                    account.UsageError = ex is SignInRequiredException || ex.Message == Language.Text("Войди снова")
                        ? Language.Text("Войди снова") : Language.Text("Нет данных");
                    account.Notify();
                }
            }
            return null;
        }
        bool CanMonitor()
        {
            return preferences.AutoSwitch && !busy && !loading && !closing && !profileStop.IsCancellationRequested &&
                installation != null && vault != null && modal == null && !Reviewing && !updates.Installing && !updates.IsOpen && DateTimeOffset.UtcNow >= auto.Throttled;
        }
        void AutoNotice(string title, string body)
        {
            if (!preferences.Notifications) return;
            try { notifications.Show(new Notice { Id = "auto:" + title, Title = Language.Text(title), Body = body }); } catch { }
        }
        async Task Monitor()
        {
            if (monitoring || renewal != null || (usageRefreshing && (forceRefresh || refreshOnEnable)) || !CanMonitor()) return;
            if (refreshOnEnable) { refreshOnEnable = false; await RefreshUsage(true, true); return; }
            if (DateTimeOffset.UtcNow < auto.Due) return;
            monitoring = true;
            probing = new CancellationTokenSource();
            int generation = auto.Generation;
            try
            {
                var current = vault.CurrentId();
                if (observed != null && observed != current) { CancelAuto(); observed = current; return; }
                observed = current;
                var source = vault.Accounts.FirstOrDefault(x => x.Id == current);
                if (source == null && current != null)
                {
                    SyncCore(true);
                    source = vault.Accounts.FirstOrDefault(x => x.Id == current);
                }
                if (source == null) { auto.Schedule(null, DateTimeOffset.UtcNow); return; }
                AutoReading active;
                if (!auto.Samples.TryGetValue(current, out active) || active == null || !active.Fresh(DateTimeOffset.UtcNow) ||
                    DateTimeOffset.UtcNow - active.Checked > TimeSpan.FromSeconds(4))
                    active = await Probe(source, probing.Token);
                if (auto.Generation != generation || !CanMonitor() || vault.CurrentId() != current) return;
                auto.Schedule(active, DateTimeOffset.UtcNow);
                if (active == null) return;
                if (active.Exhausted) auto.Initial = false;
                if (!active.Exhausted) { auto.Notified = false; if (!auto.Initial) return; }
                var runtime = autoRuntime ?? installation;
                if (!auto.Ready(generation, DateTimeOffset.UtcNow) || !runtime.Running()) return;
                var ids = vault.Accounts.Select(a => a.Id).ToArray();
                if (active.Exhausted)
                {
                    // A reset or expired cache entry must not hide a usable backup until the next full refresh.
                    foreach (var other in vault.Accounts.Where(a => a.Id != current).ToArray())
                    {
                        AutoReading cached;
                        if (auto.Samples.TryGetValue(other.Id, out cached) && cached != null && cached.Fresh(DateTimeOffset.UtcNow)) continue;
                        if (auto.Ranked(ids, current, DateTimeOffset.UtcNow).Any()) break;
                        await Probe(other, probing.Token);
                        if (!CanMonitor() || !auto.Ready(generation, DateTimeOffset.UtcNow) || vault.CurrentId() != current) return;
                    }
                }
                var candidates = auto.Ranked(ids, current, DateTimeOffset.UtcNow).ToArray();
                foreach (var sample in candidates)
                {
                    if (sample.Id == current) { auto.Initial = false; return; }
                    var target = vault.Accounts.FirstOrDefault(a => a.Id == sample.Id);
                    if (target == null) continue;
                    var fresh = DateTimeOffset.UtcNow - sample.Checked < TimeSpan.FromSeconds(3)
                        ? sample : await Probe(target, probing.Token);
                    if (!CanMonitor() || !auto.Ready(generation, DateTimeOffset.UtcNow) || vault.CurrentId() != current || !runtime.Running()) return;
                    if (fresh == null || fresh.Exhausted || fresh.Expiry <= DateTimeOffset.UtcNow) continue;
                    if (!active.Exhausted && auto.Ranked(ids, current, DateTimeOffset.UtcNow).FirstOrDefault() != fresh) continue;
                    bool committed = false;
                    busy = true; Enable();
                    try
                    {
                        await new Switcher(vault, runtime, autoVerifier ?? recentUsage.WithFallback(installation.Cli, vault.Root, VerifyUsage)).Select(target.Id, false, () =>
                        {
                            var now = DateTimeOffset.UtcNow;
                            if (!preferences.AutoSwitch || !auto.Ready(generation, now) || vault.CurrentId() != current ||
                                !active.Fresh(now) || now - active.Checked > TimeSpan.FromSeconds(60) || !fresh.Fresh(now) ||
                                now - fresh.Checked > TimeSpan.FromSeconds(60) || fresh.Expiry <= now) return false;
                            committed = true;
                            auto.Restart(now);
                            return true;
                        });
                        observed = target.Id;
                        auto.Notified = false;
                        AutoNotice("Аккаунт автоматически изменён", active.Exhausted ?
                            String.Format(Language.Text("Лимит на аккаунте {0} закончился. Выполнен вход в {1}."), source.Label, target.Label) :
                            String.Format(Language.Text("Выполнен вход в {0}."), target.Label));
                        return;
                    }
                    catch (SignInRequiredException) { auto.Samples.Remove(target.Id); }
                    catch (OperationCanceledException) { return; }
                    catch (Exception ex)
                    {
                        vault.Checkpoint("auto_switch_error_" + ex.GetType().Name);
                        auto.Samples.Remove(target.Id);
                        if (!committed) continue;
                        auto.Schedule(null, DateTimeOffset.UtcNow);
                        return;
                    }
                    finally { busy = false; Enable(); try { SyncCore(false); } catch { } }
                }
                if (active.Exhausted && !auto.Notified && ids.All(id => auto.Samples.ContainsKey(id) && auto.Samples[id] != null && auto.Samples[id].Fresh(DateTimeOffset.UtcNow)))
                {
                    auto.Notified = true;
                    AutoNotice("Нет доступных аккаунтов", Language.Text("Автосмена продолжит работу после восстановления лимитов."));
                }
            }
            catch (Exception) { auto.Schedule(null, DateTimeOffset.UtcNow); }
            finally { probing.Dispose(); probing = null; monitoring = false; }
        }
        async Task RefreshUsage(bool force, bool onEnable = false)
        {
            if (monitoring || (preferences.AutoSwitch && DateTimeOffset.UtcNow < auto.Throttled) || usageRefreshing || busy || loading || profileStop.IsCancellationRequested || vault == null) return;
            var now = DateTimeOffset.UtcNow;
            bool resetDue = vault.Accounts.Any(a => { DateTimeOffset checkedAt; return a.Limits != null && DateTimeOffset.TryParse(a.UsageCheckedAt, out checkedAt) && a.Limits.Any(w => w.ResetAt > 0 && w.ResetAt <= now.ToUnixTimeSeconds() && w.ResetAt > checkedAt.ToUnixTimeSeconds()); });
            if (!force && now - usageAttempt < TimeSpan.FromMinutes(resetDue ? 1 : 5)) return;
            if (onEnable) enabling = CancellationTokenSource.CreateLinkedTokenSource(profileStop.Token);
            var token = onEnable ? enabling.Token : profileStop.Token;
            forceRefresh = force;
            usageRefreshing = true; usageAttempt = DateTimeOffset.UtcNow; Enable();
            try
            {
                var list = preferences.AutoSwitch ? vault.Accounts.OrderBy(a => a.Active).ToArray() : vault.Accounts.ToArray();
                foreach (var account in list)
                {
                    if (busy || DateTimeOffset.UtcNow < auto.Throttled) break;
                    if (preferences.AutoSwitch && account.Active && !force) continue;
                    try
                    {
                        await CheckUsage(account, token);
                        if (token.IsCancellationRequested || busy) break;
                        if (!vault.Accounts.Contains(account)) continue;
                        if (preferences.AutoSwitch && auto.Notified && auto.Samples.ContainsKey(account.Id) && auto.Samples[account.Id] != null && !auto.Samples[account.Id].Exhausted)
                            auto.Due = DateTimeOffset.UtcNow;
                    }
                    catch (UsageThrottle ex) { auto.Samples.Remove(account.Id); auto.Throttled = DateTimeOffset.UtcNow + ex.Delay; account.AvailableResets = null; account.UsageError = Language.Text("Нет данных"); account.Notify(); }
                    catch (OperationCanceledException) { if (token.IsCancellationRequested) break; auto.Samples.Remove(account.Id); account.AvailableResets = null; account.UsageError = Language.Text("Нет связи"); account.Notify(); }
                    catch (InvalidOperationException ex) { auto.Samples.Remove(account.Id); account.AvailableResets = null; account.UsageError = ex is SignInRequiredException || ex.Message == Language.Text("Войди снова") ? Language.Text("Войди снова") : Language.Text("Нет данных"); account.Notify(); }
                    catch (Exception ex) { auto.Samples.Remove(account.Id); account.AvailableResets = null; account.UsageError = Language.Text("Нет связи"); account.Notify(); vault.Checkpoint("usage_error_" + ex.GetType().Name); }

                }
            }
            finally
            {
                if (onEnable) { enabling.Dispose(); enabling = null; }
                usageRefreshing = false; Enable();
            }
            if (token.IsCancellationRequested) return;
            if (preferences.AutoSwitch && force && vault.Accounts.Any(a => a.Active && auto.Samples.ContainsKey(a.Id) && auto.Samples[a.Id] != null && auto.Samples[a.Id].Exhausted) && !auto.Notified)
                auto.Due = DateTimeOffset.UtcNow;
            await Monitor();
        }
        Func<Notice, DateTimeOffset, bool> sendReset;
        ResetAnnouncement announcement;
        DateTimeOffset nextFeed, lastFeed, retryToast;
        bool fetchingFeed;
        int feedFailures;
        string HideKey(DateTimeOffset now)
        {
            return announcement.Id + ":" + now.ToLocalTime().ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        }

        async void CheckAnnouncements()
        {
            if (profileStop.IsCancellationRequested) return;
            var now = DateTimeOffset.UtcNow;
            if (!preferences.ResetNews)
            {
                announcement = null;
                nextFeed = DateTimeOffset.MinValue;
                Find<Border>("ResetPin").Visibility = Visibility.Collapsed;
                return;
            }
            RenderAnnouncement(now);
            if (fetchingFeed || now < nextFeed) return;
            fetchingFeed = true;
            try
            {
                var result = await ResetAnnouncement.Fetch(profileStop.Token);
                if (profileStop.IsCancellationRequested || !preferences.ResetNews) return;
                lastFeed = DateTimeOffset.UtcNow;
                nextFeed = lastFeed.AddMinutes(5);
                feedFailures = 0;
                announcement = result;
                RenderAnnouncement(lastFeed);
            }
            catch (Exception)
            {
                feedFailures = Math.Min(3, feedFailures + 1);
                nextFeed = DateTimeOffset.UtcNow.AddMinutes(Math.Min(30, 5 << feedFailures));
            }
            finally { fetchingFeed = false; }
        }

        void RenderAnnouncement(DateTimeOffset now)
        {
            var pin = Find<Border>("ResetPin");
            if (!preferences.ResetNews || announcement == null || announcement.At <= now ||
                now - lastFeed > TimeSpan.FromMinutes(30) || preferences.HiddenReset == HideKey(now))
            {
                pin.Visibility = Visibility.Collapsed;
                return;
            }
            var label = announcement.Label(now, TimeZoneInfo.Local);
            Text("ResetTime").Text = label;
            pin.Visibility = Visibility.Visible;
            if (!preferences.Notifications || preferences.SentReset == announcement.Key || now < retryToast) return;
            retryToast = now.AddMinutes(5);
            try
            {
                var notice = new Notice { Id = "tibo:" + announcement.Id, Title = Language.Text("Сброс лимитов Codex"), Body = label + " · @thsottiaux" };
                if (!sendReset(notice, announcement.At)) return;
                preferences.SentReset = announcement.Key;
                preferences.Save();
            }
            catch (Exception ex) { Report(ex); }
        }

        void FlushNotifications(bool force)
        {
            if (vault == null || profileStop.IsCancellationRequested || (!force && DateTimeOffset.UtcNow - notificationAttempt < TimeSpan.FromMinutes(1))) return;
            notificationAttempt = DateTimeOffset.UtcNow;
            bool changed = false;
            foreach (var account in vault.Accounts)
            {
                if (account.PendingNotifications == null) continue;
                foreach (var notice in account.PendingNotifications.ToArray())
                {
                    try
                    {
                        if (!preferences.Allows(notice)) { account.PendingNotifications.Remove(notice); changed = true; continue; }
                        DateTimeOffset created;
                        if (DateTimeOffset.TryParse(notice.CreatedAt, out created) && DateTimeOffset.UtcNow - created < TimeSpan.FromDays(1))
                        {
                            if (!notifications.Show(notice)) continue;
                            vault.Checkpoint("notification_sent");
                        }
                        account.PendingNotifications.Remove(notice); changed = true;
                    }
                    catch (Exception ex) { vault.Checkpoint("notification_error_" + ex.GetType().Name); }
                }
            }
            if (changed) try { vault.SaveIndex(); } catch (Exception ex) { vault.Checkpoint("notification_save_error_" + ex.GetType().Name); }
        }
        async Task RefreshProfiles(bool force)
        {
            if (profileRefreshing || profileStop.IsCancellationRequested || vault == null) return;
            profileRefreshing = true; Enable();
            try
            {
                foreach (var account in vault.Accounts.ToArray())
                {
                    DateTimeOffset checkedAt;
                    if (!force && DateTimeOffset.TryParse(account.ProfileCheckedAt, out checkedAt) && DateTimeOffset.UtcNow - checkedAt < TimeSpan.FromHours(6)) continue;
                    byte[] credentials = null;
                    try
                    {
                        credentials = vault.Load(account.Id);
                        var path = await profiles.ReadAvatar(credentials, vault.Root, profileStop.Token);
                        if (profileStop.IsCancellationRequested) break;
                        if (!vault.Accounts.Contains(account)) continue;
                        if (path != null)
                        {
                            account.AvatarPath = path;
                            account.ProfileCheckedAt = DateTimeOffset.UtcNow.ToString("o");
                            account.Notify(); vault.SaveIndex();
                            vault.Checkpoint(String.IsNullOrEmpty(path) ? "profile_without_avatar" : "profile_avatar_updated");
                        }
                        else vault.Checkpoint("profile_avatar_unavailable");
                    }
                    catch (OperationCanceledException) { if (profileStop.IsCancellationRequested) break; vault.Checkpoint("profile_avatar_timeout"); }
                    catch (Exception ex) { vault.Checkpoint("profile_avatar_error_" + ex.GetType().Name); }
                    finally { if (credentials != null) Array.Clear(credentials, 0, credentials.Length); }
                }
            }
            finally { profileRefreshing = false; Enable(); }
        }
        void Enable()
        {
            Button("Settings").IsEnabled = !busy;
            Button("Add").IsEnabled = !busy && !loading && installation != null && vault != null;
            Button("Refresh").IsEnabled = !busy && !loading && !profileRefreshing && !usageRefreshing;
            Button("Restore").IsEnabled = !busy && !loading && installation != null && vault != null && vault.HasRecovery;
            Button("DataFolder").IsEnabled = vault != null && !busy;
            Find<ItemsControl>("Accounts").IsEnabled = !busy && !loading && installation != null;
        }
        sealed class AccountTransition
        {
            readonly Window window;
            readonly ItemsControl list;
            readonly ScrollViewer viewport;
            readonly string view;
            readonly Stopwatch timer = new Stopwatch();
            readonly System.Collections.Generic.List<Tile> tiles = new System.Collections.Generic.List<Tile>();
            bool switched;
            bool finished;
            sealed class Tile
            {
                public Border Panel;
                public Rect From, To;
                public MatrixTransform Transform;
                public ScaleTransform ContentScale;
                public int Index;
            }

            public AccountTransition(Window window, string view)
            {
                this.window = window;
                this.view = view;
                list = (ItemsControl)window.FindName("Accounts");
                viewport = (ScrollViewer)window.FindName("AccountScroll");
            }

            public void Start()
            {
                if (!SystemParameters.ClientAreaAnimation || list.Items.Count == 0 || !list.IsVisible)
                {
                    Finish();
                    return;
                }
                viewport.IsHitTestVisible = false;
                Collect(false);
                timer.Start();
                CompositionTarget.Rendering += Frame;
                window.IsVisibleChanged += VisibilityChanged;
                window.Closed += Closed;
            }

            void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs args) { if (!window.IsVisible) Finish(); }
            void Closed(object sender, EventArgs args) { Finish(); }
            void Frame(object sender, EventArgs args)
            {
                double elapsed = timer.Elapsed.TotalMilliseconds;
                if (elapsed >= 360) { Finish(); return; }
                Render(elapsed);
            }

            Rect Fold(int index)
            {
                double width = viewport.ActualWidth;
                if (view == "Grid")
                {
                    double half = (width - 10) / 2;
                    return new Rect((index % 2) * (half + 10), index * 97, half, 89);
                }
                if (view == "List") return new Rect(0, index * 145, width, 135);
                double column = (width - 10) / 2;
                return new Rect((index % 2) * (column + 10), index * 150, column, 140);
            }

            void Collect(bool entering)
            {
                for (int i = 0; i < list.Items.Count; i++)
                {
                    var item = list.ItemContainerGenerator.ContainerFromIndex(i) as FrameworkElement;
                    if (item == null || VisualTreeHelper.GetChildrenCount(item) == 0) continue;
                    var panel = VisualTreeHelper.GetChild(item, 0) as Border;
                    if (panel == null || panel.ActualWidth <= 0 || panel.ActualHeight <= 0) continue;
                    var bounds = new Rect(panel.TranslatePoint(new Point(), viewport), panel.RenderSize);
                    var fold = Fold(i);
                    if (bounds.Top >= viewport.ActualHeight && fold.Top >= viewport.ActualHeight) break;
                    if (bounds.Bottom <= 0) continue;
                    var transform = new MatrixTransform();
                    panel.RenderTransform = transform;
                    panel.ClipToBounds = true;
                    var scale = new ScaleTransform();
                    panel.Child.RenderTransformOrigin = new Point(.5, .5);
                    panel.Child.RenderTransform = scale;
                    tiles.Add(new Tile { Index = i, Panel = panel, Transform = transform, ContentScale = scale,
                        From = entering ? fold : bounds, To = entering ? bounds : fold });
                }
            }

            static double Ease(double t)
            {
                t = Math.Max(0, Math.Min(1, t));
                return t * t * (3 - 2 * t);
            }

            internal void Render(double elapsed)
            {
                if (!switched && elapsed >= 150)
                {
                    ClearTiles();
                    ApplyAccountView(window, view);
                    switched = true;
                    viewport.UpdateLayout();
                    Collect(true);
                }
                foreach (var tile in tiles)
                {
                    double t = switched ? (elapsed - 150) / 210 : elapsed / 150;
                    double delay = Math.Min(4, tile.Index) * .035;
                    double x = Ease(t), y = x;
                    if (view == "Grid")
                    {
                        if (!switched) x = Ease(t * 1.45);
                        else y = Ease(t * 1.12);
                    }
                    else if (view == "Cards")
                    {
                        if (!switched) y = Ease(t);
                        else x = Ease(t * 1.3);
                    }
                    else if (!switched) y = Ease(t * 1.05);
                    var a = tile.From;
                    var b = tile.To;
                    var origin = switched ? b : a;
                    tile.Transform.Matrix = new Matrix(
                        (a.Width + (b.Width - a.Width) * x) / origin.Width, 0, 0,
                        (a.Height + (b.Height - a.Height) * y) / origin.Height,
                        a.X + (b.X - a.X) * x - origin.X, a.Y + (b.Y - a.Y) * y - origin.Y);
                    double sx = tile.Transform.Matrix.M11;
                    double sy = tile.Transform.Matrix.M22;
                    double uniform = Math.Min(1, Math.Min(sx, sy));
                    tile.ContentScale.ScaleX = uniform / sx;
                    tile.ContentScale.ScaleY = uniform / sy;
                    tile.Panel.Child.Opacity = switched ? Ease((t - delay) / .76) : 1 - Ease(t * 1.15);
                }
            }

            void ClearTiles()
            {
                foreach (var tile in tiles)
                {
                    tile.Panel.ClearValue(UIElement.RenderTransformProperty);
                    tile.Panel.ClearValue(UIElement.ClipToBoundsProperty);
                    tile.Panel.Child.ClearValue(UIElement.RenderTransformOriginProperty);
                    tile.Panel.Child.ClearValue(UIElement.RenderTransformProperty);
                    tile.Panel.Child.ClearValue(UIElement.OpacityProperty);
                }
                tiles.Clear();
            }

            public void Finish()
            {
                if (finished) return;
                finished = true;
                CompositionTarget.Rendering -= Frame;
                window.IsVisibleChanged -= VisibilityChanged;
                window.Closed -= Closed;
                ClearTiles();
                viewport.ClearValue(UIElement.IsHitTestVisibleProperty);
                if (!switched) ApplyAccountView(window, view);
            }
        }



        static string NextView(string view)
        {
            return view == "List" ? "Grid" : view == "Grid" ? "Cards" : "List";
        }
        internal static void ApplyAccountView(Window window, string view)
        {
            if (view != "List" && view != "Grid") view = "Cards";
            var list = (ItemsControl)window.FindName("Accounts");
            list.ItemsPanel = (ItemsPanelTemplate)window.FindResource(view == "Grid" ? "TwoColumns" : "SingleColumn");
            list.ItemTemplate = (DataTemplate)window.FindResource(view);
            list.Margin = view == "Grid" ? new Thickness(-5, 0, -5, 0) : new Thickness(0);
            ((ScrollViewer)window.FindName("AccountScroll")).ScrollToTop();
            ((CoolIcon)window.FindName("ViewIcon")).Kind = view;
            var button = (Button)window.FindName("AccountView");
            string tip = view == "List" ? "Показать сеткой" : view == "Grid" ? "Показать карточками" : "Показать списком";
            Localizer.SetTip(button, tip);
            Localizer.SetName(button, tip);
        }
        void RefreshLanguage(object sender, EventArgs args)
        {
            RenderAnnouncement(DateTimeOffset.UtcNow);
            var accounts = Find<ItemsControl>("Accounts");
            foreach (var account in accounts.Items.OfType<Account>()) account.Notify();
            if (vault != null || accounts.Items.Count > 0) Text("AccountCount").Text = Language.Accounts(accounts.Items.Count);
        }
        public void Report(Exception ex) { LocalFiles.LogFailure("ui", ex); }
        string Stamp()
        {
            var file = new FileInfo(vault.AuthPath);
            return file.Exists ? file.LastWriteTimeUtc.Ticks + ":" + file.Length : "absent";
        }
        void Sync(bool explicitCapture)
        {
            if (busy || loading || vault == null) return;
            try { if (!explicitCapture && Stamp() == lastStamp) return; SyncCore(explicitCapture); }
            catch (Exception ex) { Report(ex); }
        }
        void SyncCore(bool capture)
        {
            var stamp = Stamp();
            if (capture || stamp != lastStamp)
            {
                var id = vault.CurrentId();
                if (id != null) vault.Capture(capture);
                lastStamp = Stamp();
            }
            var current = vault.CurrentId();
            foreach (var account in vault.Accounts) account.Active = current == account.Id;
            var list = Find<ItemsControl>("Accounts");
            var ordered = vault.Accounts.OrderByDescending(a => a.Active).ToArray();
            var visible = list.ItemsSource as System.Collections.Generic.IEnumerable<Account>;
            if (visible == null || !visible.SequenceEqual(ordered)) list.ItemsSource = ordered;
            else foreach (var account in ordered) account.Notify();
            Text("Empty").Visibility = vault.Accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Find<Border>("EmptyPanel").Visibility = vault.Accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            var count = vault.Accounts.Count;
            Text("AccountCount").Text = Language.Accounts(count);
            Enable();
        }
        void Open(string type, string title, string body, string action)
        {
            modal = type;
            Localizer.Set(Text("DialogTitle"), title); Localizer.Set(Text("DialogBody"), body);
            Text("DialogBody").Visibility = String.IsNullOrEmpty(body) ? Visibility.Collapsed : Visibility.Visible;
            Localizer.Set(Button("DialogAccept"), action); Button("DialogAccept").Visibility = Visibility.Visible;
            Button("DialogCancel").Visibility = Visibility.Visible;
            Find<TextBox>("NameInput").Visibility = Visibility.Collapsed;
            Text("NameLabel").Visibility = Visibility.Collapsed;
            Find<TextBox>("NoteInput").Visibility = Visibility.Collapsed;
            Text("NoteLabel").Visibility = Visibility.Collapsed;
            Button("LoginLink").Visibility = Visibility.Collapsed;
            Find<Grid>("Overlay").Visibility = Visibility.Visible;
            Find<Grid>("MainContent").IsEnabled = false;
            Button("DialogCancel").Focus();
        }
        void Dismiss()
        {
            Find<Grid>("Overlay").Visibility = Visibility.Collapsed;
            Find<Grid>("MainContent").IsEnabled = true;
            modal = null;
            Button("Add").Focus();
        }
        void Cancel()
        {
            if (modal == "switching") return;
            if (loginActive) { loginCancellation.Cancel(); Button("DialogCancel").IsEnabled = false; return; }
            var pending = decision; decision = null;
            Dismiss();
            if (pending != null) pending.TrySetResult(false);
        }
        void Accept()
        {
            if (modal == "auto") { Dismiss(); try { SetAuto(true); } catch (Exception ex) { Report(ex); } return; }
            if (modal == "error") { Dismiss(); return; }
            if (modal == "rename")
            {
                var name = Find<TextBox>("NameInput").Text.Trim();
                if (name.Length == 0) { Localizer.Set(Text("DialogBody"), Language.Text("Введи название аккаунта.")); Text("DialogBody").Visibility = Visibility.Visible; return; }
                var previousName = selection.Label;
                var previousNote = selection.Note;
                try { selection.Label = name; selection.Note = Find<TextBox>("NoteInput").Text.Trim(); vault.SaveIndex(); Dismiss(); SyncCore(false); }
                catch (Exception ex) { selection.Label = previousName; selection.Note = previousNote; selection.Notify(); Report(ex); }
            }
            else if (modal == "remove")
            {
                try { vault.Remove(selection); Dismiss(); SyncCore(false);  }
                catch (Exception ex) { Report(ex); Dismiss(); }
            }
            else if (decision != null) { var pending = decision; decision = null; Dismiss(); pending.TrySetResult(true); }
        }
        bool requireLive;
        async Task<bool> Confirm(string title, string body)
        {
            if (decision != null || busy) return false;
            CancelAuto();
            var result = new TaskCompletionSource<bool>(); decision = result;
            requireLive = LiveSwitch.Available(vault.AuthPath);
            Open("confirm", title, requireLive ? Language.Text("Окно и текущий чат останутся открыты. Дождись завершения задач.") : body, Language.Text(requireLive ? "Переключить" : "Перезапустить"));
            return await result.Task;
        }
        async Task Select(Account account)
        {
            if (busy || installation == null) return;
            if (vault.CurrentId() == account.Id)
            {
                busy = true; Enable();
                try { await installation.Start();  }
                catch (Exception ex) { Report(ex); }
                finally { busy = false; Enable(); }
                return;
            }
            if (await Confirm("Переключиться на «" + account.Label + "»?", Language.Text("Codex перезапустится. Дождись завершения задач перед переключением."))) await Switch(account.Id, false);
        }
        async Task Restore()
        {
            if (!busy && vault != null && vault.HasRecovery && await Confirm(Language.Text("Вернуть предыдущий вход?"), Language.Text("Codex перезапустится с аккаунтом из последней резервной копии."))) await Switch(null, true);
        }
        async Task Switch(string id, bool restore)
        {
            CancelAuto();
            Exception failure = null;
            busy = true; Enable();
            Open("switching", Language.Text("Переключение…"), Language.Text(requireLive ? "Проверяем выбранный аккаунт…" : "Codex закроется и откроется с выбранным аккаунтом."), "");
            Button("DialogAccept").Visibility = Visibility.Collapsed;
            Button("DialogCancel").Visibility = Visibility.Collapsed;
            try
            {
                if (renewal != null && (restore || renewingId == id || renewingId == vault.CurrentId())) { try { await renewal; } catch { } }
                if (!requireLive || installation == null || !File.Exists(installation.Cli)) installation = await Installation.Find();
                installation.Trace = vault.Checkpoint;
                await new Switcher(vault, installation, requireLive ? recentUsage.WithFallback(installation.Cli, vault.Root, VerifyUsage) : new OfficialAuthVerifier(installation.Cli, vault.Root)).Select(id, restore, null, requireLive);
            }
            catch (Exception ex) { failure = ex; Report(ex); }
            finally { busy = false; Dismiss(); try { SyncCore(false); } catch { } Enable(); }
            if (failure != null)
            {
                var message = failure is InvalidOperationException ? failure.Message : Language.Text("Не удалось переключить аккаунт. Входы сохранены. Попробуй ещё раз.");
                Open("error", Language.Text("Не удалось переключить аккаунт"), message, Language.Text("Понятно"));
                Button("DialogCancel").Visibility = Visibility.Collapsed;
            }
        }
        async Task Add()
        {
            if (busy || installation == null || vault == null) return;
            Exception failure = null;
            bool alreadySaved = false;
            CancelAuto();
            busy = true; loginActive = true; Enable();
            loginCancellation = new CancellationTokenSource();
            var folder = Path.Combine(vault.Root, "login-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            loginUrl = null;
            Open("login", Language.Text("Добавить аккаунт"), Language.Text("Войди в нужный аккаунт на странице ChatGPT. Текущий вход Codex останется активным."), "");
            Button("DialogAccept").Visibility = Visibility.Collapsed;
            try
            {
                loginProcess = installation.Login(folder, url => window.Dispatcher.BeginInvoke(new Action(() => { if (closing || !loginActive) return; loginUrl = url; Button("LoginLink").Visibility = Visibility.Visible; })));
                var until = DateTime.UtcNow.AddMinutes(10);
                while (!loginProcess.HasExited)
                {
                    loginCancellation.Token.ThrowIfCancellationRequested();
                    if (DateTime.UtcNow > until) throw new InvalidOperationException(Language.Text("Время ожидания входа истекло. Нажми «Добавить аккаунт» и попробуй ещё раз."));
                    await Task.Delay(250);
                }
                loginProcess.WaitForExit();
                loginCancellation.Token.ThrowIfCancellationRequested();
                var auth = Path.Combine(folder, "auth.json");
                if (loginProcess.ExitCode != 0 || !File.Exists(auth)) throw new InvalidOperationException(Language.Text("Вход не завершён. Повтори попытку через официальный вход ChatGPT."));
                var bytes = File.ReadAllBytes(auth);
                try
                {
                    var identity = Identity.Read(bytes);
                    alreadySaved = vault.Accounts.Any(a => a.Id == identity.Id);
                    vault.Save(bytes, null);
                }
                finally { Array.Clear(bytes, 0, bytes.Length); }
            }
            catch (OperationCanceledException) {  }
            catch (Exception ex) { failure = ex; Report(ex); }
            finally
            {
                if (loginProcess != null)
                {
                    try { if (!loginProcess.HasExited) { loginProcess.Kill(); loginProcess.WaitForExit(3000); } } catch { }
                    loginProcess.Dispose(); loginProcess = null;
                }
                try { if (Directory.Exists(folder) && Path.GetDirectoryName(Path.GetFullPath(folder)) == vault.Root && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0) Directory.Delete(folder, true); }
                catch (Exception ex) { Report(ex); }
                loginUrl = null; loginActive = false; busy = false;
                loginCancellation.Dispose(); loginCancellation = null;
                Button("DialogCancel").IsEnabled = true;
                Dismiss(); try { SyncCore(false); } catch { } Enable();
                if (closing) window.Close();
            }
            if (!closing && (failure != null || alreadySaved))
            {
                var message = failure != null
                    ? (failure is InvalidOperationException ? failure.Message : Language.Text("Не удалось добавить аккаунт. Попробуй ещё раз."))
                    : Language.Text("Этот аккаунт уже есть в списке. Его данные обновлены.");
                Open("error", Language.Text("Добавление аккаунта"), message, Language.Text("Понятно"));
                Button("DialogCancel").Visibility = Visibility.Collapsed;
            }
            if (!closing) await Task.WhenAll(RefreshProfiles(false), RefreshUsage(true));
        }
        void OnClosing(object sender, CancelEventArgs e)
        {
            if (!exitRequested && !systemClosing) { e.Cancel = true; window.Hide(); return; }
            if (busy && !loginActive && !systemClosing) { e.Cancel = true; exitRequested = false; return; }
            if (loginActive && !systemClosing)
            {
                e.Cancel = true; closing = true; loginCancellation.Cancel(); return;
            }
            timer.Stop();
            autoTimer.Stop();
            CancelAuto();
            profileStop.Cancel();
        }
        public void RequestExit()
        {
            if (busy && !loginActive)
            {
                window.Show(); window.WindowState = WindowState.Normal; window.Activate();
                return;
            }
            exitRequested = true;
            window.Close();
        }
        public void SystemShutdown() { systemClosing = true; exitRequested = true; if (loginCancellation != null) loginCancellation.Cancel(); }
    }
}
