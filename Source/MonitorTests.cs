// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using System.Diagnostics;

namespace CodexSwitch
{
    public sealed partial class SettingsView
    {
        public bool LayoutFits()
        {
            Render();
            panel.Measure(new Size(panel.Width, Double.PositiveInfinity));
            var hint = content.Children.OfType<System.Windows.Controls.TextBlock>().Last();
            var toggle = content.Children.OfType<System.Windows.Controls.Border>().Select(b => b.Child)
                .OfType<System.Windows.Controls.Grid>().SelectMany(g => g.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>())
                .Single(x => System.Windows.Automation.AutomationProperties.GetName(x) == (Language.English ? "Auto-switch" : "Автосмена"));
            return toggle.IsChecked == false && hint.Text.StartsWith(Language.English ? "Automatically switch" : "Автоматически переключаться") &&
                panel.DesiredSize.Height > 300 && panel.DesiredSize.Height < window.Height;
        }
    }

    public sealed partial class Controller
    {
        static void Check(bool ok, string description)
        {
            if (!ok) throw new Exception(description);
            Console.WriteLine("PASS: " + description);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Dispatcher.BeginInvoke(new Action(async () =>
            {
                try { await RunFixture(args[0]); app.Shutdown(0); }
                catch (Exception ex) { Console.WriteLine("FAIL: " + ex); app.Shutdown(1); }
            }));
            return app.Run();
        }

        static UsageSnapshot Snapshot(double five, double week, bool limit)
        {
            return ProfileService.ParseUsage(Identity.Json.Serialize(new {
                plan_type = "plus",
                rate_limit = new {
                    allowed = !limit, limit_reached = limit,
                    primary_window = new { limit_window_seconds = 18000, used_percent = five, reset_after_seconds = 5000 },
                    secondary_window = new { limit_window_seconds = 604800, used_percent = week, reset_after_seconds = 50000 }
                },
                additional_rate_limits = new[] { new { rate_limit = new { primary_window = new { used_percent = 100, limit_window_seconds = 18000 } } } }
            }), DateTimeOffset.UtcNow);
        }

        sealed class SelectiveVerifier : IAuthVerifier
        {
            public string Rejected;
            public int Calls;
            public Task<byte[]> Verify(byte[] data)
            {
                Calls++;
                if (Identity.Read(data).Id == Rejected) throw new SignInRequiredException();
                return Task.FromResult((byte[])data.Clone());
            }
        }

        static void TestPolicy()
        {
            var now = DateTimeOffset.UtcNow;
            var state = new AutoPolicy();
            Action<string, int, double, double> add = (id, days, five, week) =>
            {
                var data = Snapshot(five, week, five == 100 || week == 100);
                if (id == "free") data.Plan = "free";
                state.Samples[id] = AutoReading.Read(new Account { Id = id, SubscriptionUntil = days == 0 ? null : now.AddDays(days).ToString("o") }, data, now);
            };
            add("A", 2, 70, 5); add("B", 15, 0, 0); add("C", 5, 30, 0); add("D", 1, 100, 0);
            add("E", 1, 2, 100); add("free", 0, 0, 0); add("unknown", 0, 98, 0);
            Func<string> order = () => String.Join(",", state.Ranked(state.Samples.Keys, "B", now).Select(x => x.Id));
            add("expired", -1, 0, 31);
            Check(order() == "A,C,B,expired,unknown,free", "live Plus with a past billing date ranks by quota among undated plans");
            add("expired", -1, 0, 100);
            Check(order() == "A,C,B,unknown,free", "exhausted Plus stays excluded after billing date");
            add("F", 2, 10, 55);
            Check(order().StartsWith("F,A,"), "equal dates use minimum remaining quota");
            add("D", 1, 99.99, 0);
            Check(order().StartsWith("D,") && state.Samples["D"].Remaining > 0, "recovery, fractional percentages and unnamed extra limits");
            Check(!state.Ranked(state.Samples.Keys, "A", now.AddMinutes(6)).Any(), "stale readings are excluded");
            Check(AutoReading.Read(new Account(), Snapshot(100, 0, false), now) == null && AutoReading.Read(new Account(), null, now) == null, "inconsistent or absent data is inconclusive");
            state.Schedule(null, now); state.Schedule(null, now);
            Check(state.Due == now.AddSeconds(16), "network errors back off");
            state.Throttled = now + new UsageThrottle(TimeSpan.FromSeconds(180)).Delay;
            Check(!state.Ready(0, now.AddMinutes(2)) && state.Ready(0, now.AddMinutes(3)), "server retry delay overrides normal polling");
            state.Throttled = DateTimeOffset.MinValue;
            state.Restart(now); state.Restart(now.AddMinutes(1));
            Check(!state.Ready(0, now.AddMinutes(2)) && state.Ready(0, now.AddMinutes(10)), "restart circuit breaker");
            state.Reset(true, now); int generation = state.Generation; state.Reset(false, now);
            Check(!state.Ready(generation, now) && !state.Initial && state.Due > now, "manual selection invalidates pending checks");
        }

        static void TestAnnouncements(Controller ui, string root)
        {
            var now = DateTimeOffset.Parse("2026-12-11T21:03:00Z");
            const string id = "2131494304573215049";
            Func<string,string> feed = body => Identity.Json.Serialize(new {
                profile = new { handle = "thsottiaux" }, source_scope = "timeline", stale = false, fetched_at = now.ToString("o"),
                tweets = new[] { new { id, url = "https://x.com/thsottiaux/status/" + id, at = "2026-12-11T21:00:18Z", text = body } }
            });
            Func<string,ResetAnnouncement> parse = body => ResetAnnouncement.Parse(feed(body),now);
            Language.Set("ru", false);
            var utc = TimeZoneInfo.Utc;
            var moscow = TimeZoneInfo.CreateCustomTimeZone("test",TimeSpan.FromHours(3),"test","test");
            var item = parse("Reset lands by 8pm PST. Enjoy.");
            Check(item.Label(now,moscow) == "Сегодня до 07:00" && item.Label(now,utc) == "Завтра до 04:00", "Tibo deadline converted across midnight");
            Check(parse("Global reset tomorrow around 4pm PST.").Kind == "около" &&
                parse("Global reset tomorrow around 4pm PST.").At == DateTimeOffset.Parse("2026-12-13T00:00:00Z"), "approximate Pacific time");
            Check(parse("Reset in 30 minutes").At == DateTimeOffset.Parse("2026-12-11T21:30:18Z"), "relative time uses publication date");
            Check(parse("Reset at 10pm UTC").Label(now, utc) == "Сегодня в 22:00", "exact time");
            Check(parse("Reset landed.") == null && parse("Reset at 9am PST") == null && parse("Reset at 9pm") == null &&
                parse("Maybe a reset at 11pm UTC?") == null && parse("Banked reset at 11pm UTC") == null, "reject guesses, banked credits, missing time zones and expired times");
            Check(ResetAnnouncement.Parse(feed("Reset at 11pm UTC").Replace("x.com/", "example.com/"),now) == null, "reject foreign URLs");
            bool stale = false;
            try { ResetAnnouncement.Parse(feed("Reset at 11pm UTC"), now.AddHours(1)); } catch (FormatException) { stale = true; }
            Check(stale,"ignore stale feed");
            var prefs = ui.preferences;
            int sent = 0;
            ui.sendReset = (notice, end) => { sent++; return end == item.At && notice.Body.Contains("@thsottiaux"); };
            ui.lastFeed = now;
            ui.announcement = item;
            prefs.Notifications = true;
            ui.RenderAnnouncement(now);
            ui.RenderAnnouncement(now);
            var pin = ui.Find<System.Windows.Controls.Border>("ResetPin");
            Check(sent == 1 && pin.Visibility == Visibility.Visible && !ui.window.IsVisible, "pinned and one toast when hidden");
            ui.Button("ResetHide").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            var persisted = Identity.Json.Deserialize<Preferences>(File.ReadAllText(Path.Combine(root,"prefs.json")));
            Check(persisted.HiddenReset == ui.HideKey(DateTimeOffset.Now) && persisted.SentReset == item.Key && pin.Visibility == Visibility.Collapsed, "dismissal and sent key persisted");
            prefs.HiddenReset = ui.HideKey(now);
            ui.RenderAnnouncement(now);
            Check(pin.Visibility == Visibility.Collapsed && sent == 1,"dismiss until local midnight");
            prefs.HiddenReset = null;
            ui.RenderAnnouncement(item.At);
            Check(pin.Visibility == Visibility.Collapsed, "expired announcement disappears");
            ui.announcement = null;
            prefs.Notifications = false;
        }

        static async Task TestAutoRetry(string root)
        {
            var store = new Vault(Path.Combine(root,"vault"),Path.Combine(root,"profile","auth.json"));
            Vault.AtomicWrite(store.AuthPath,Tests.Auth("a","user","a"));
            var a = store.Capture(true);
            var b = store.Save(Tests.Auth("b","user","b"),"Other");
            var prefs = new Preferences(Path.Combine(root,"preferences"),@"Software\CodexSwitchFixture") { Notifications=false, AutoSwitch=true };
            var runtime = new FakeRuntime { CannotStop=true };
            var ui = new Controller(Program.LoadWindow(),prefs,(bytes,token) => {
                bool empty = Identity.Read(bytes).Id == a.Id;
                return Task.FromResult(Snapshot(empty ? 100 : 10,20,empty));
            },runtime,new SelectiveVerifier());
            ui.vault=store;
            ui.installation=new Installation();
            ui.loading=false;
            ui.SyncCore(false);
            ui.auto.Due=DateTimeOffset.MinValue;
            await ui.Monitor();
            Check(runtime.Stops == 1 && store.CurrentId() == a.Id, "temporary runtime failure keeps current account");
            runtime.CannotStop=false;
            ui.auto.Due=DateTimeOffset.MinValue;
            await ui.Monitor();
            Check(runtime.Starts == 1 && store.CurrentId() == b.Id, "automatic retry succeeds without toggling automation");
        }

        static async Task TestRenewal(string root)
        {
            var store = new Vault(Path.Combine(root,"vault"),Path.Combine(root,"profile","auth.json"));
            var old = Tests.Auth("active","user","old");
            var fresh = Tests.Auth("active","user","renewed");
            Vault.AtomicWrite(store.AuthPath,old);
            var active = store.Capture(true);
            var other = store.Save(Tests.Auth("other","user","old"),"Other");
            var prefs = new Preferences(Path.Combine(root,"preferences"),@"Software\CodexSwitchFixture") { Notifications = false };
            var verifier = new FakeAuthVerifier { Result = fresh };
            var runtime = new FakeRuntime();
            var ui = new Controller(Program.LoadWindow(),prefs,(bytes,token) => {
                if (System.Text.Encoding.UTF8.GetString(bytes).Contains("TEST_ACCESS_old"))
                    throw new InvalidOperationException(Language.Text("Войди снова"));
                return Task.FromResult(Snapshot(20,30,false));
            },runtime,verifier);
            ui.vault=store;
            ui.installation=new Installation();
            ui.loading=false;
            ui.SyncCore(false);
            await ui.CheckUsage(active,CancellationToken.None);
            Check(store.Load(active.Id).SequenceEqual(fresh) && File.ReadAllBytes(store.AuthPath).SequenceEqual(fresh) &&
                active.UsageError == null && runtime.Stops == 0 && ui.modal == null, "active 401 renews quietly and retries usage");
            verifier.Result=Tests.Auth("other","user","renewed");
            await ui.CheckUsage(other,CancellationToken.None);
            Check(store.Load(other.Id).SequenceEqual(verifier.Result) && File.ReadAllBytes(store.AuthPath).SequenceEqual(fresh)
                && verifier.Calls == 2, "inactive renewal does not replace active credentials");
            store.Save(Tests.Auth("other","user","old"),null);
            verifier.Reject=true;
            await ui.RefreshUsage(true);
            await ui.RefreshUsage(true);
            Check(store.Accounts.Count == 2 && store.CurrentId() == active.Id && verifier.Calls == 3 &&
                ui.modal == null && other.UsageError == Language.Text("Войди снова"), "revoked sign-in retained without repeated refresh or modal");
            verifier.Reject=false;
            var expired=System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(old).Replace("TEST_ACCESS_old","e30.eyJleHAiOjF9.sig"));
            Check(OfficialAuthVerifier.Expiring(expired,DateTimeOffset.UtcNow) && !OfficialAuthVerifier.Expiring(old,DateTimeOffset.UtcNow),
                "expiry hint accepts expired JWT and ignores opaque credentials");
        }

        static async Task RunFixture(string root)
        {
            TestPolicy();
            Check(LiveSwitch.DesktopAlias("OpenAI.Codex_test!App") == Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Microsoft\WindowsApps\OpenAI.Codex_test\chatgpt-desktop.exe"), "desktop uses the package alias");
            Check(LiveSwitch.Desktop("OpenAI.Codex_missing!App", "codex.exe") == null,
                "missing alias falls back to Store activation");
            Check(LiveSwitch.DesktopAlias("OpenAI.Codex_test!Skydive") == null, "reject unrelated app entry point");
            var proof = new RecentUsage();
            var dataA = Tests.Auth("a","user","a");
            int requests = 0;
            var fast = proof.WithFallback(null,null, bytes => { requests++; return Task.FromResult(true); });
            proof.Remember(dataA,DateTimeOffset.UtcNow.AddSeconds(-23));
            var selected = await fast.Verify(dataA);
            Check(requests == 0 && selected.SequenceEqual(dataA) && selected != dataA, "23-second old successful check skips server startup");
            await fast.Verify(Tests.Auth("a","user","other"));
            Check(requests == 1, "changed credentials require fresh verification");
            proof.Remember(dataA,DateTimeOffset.UtcNow.AddMinutes(-6));
            await fast.Verify(dataA);
            await fast.Verify(dataA);
            Check(requests == 2, "stale proof rechecked once and reused");
            proof.Forget(dataA);
            await fast.Verify(dataA);
            Check(requests == 3, "unauthorized responses invalidate recent proof");
            await TestRenewal(Path.Combine(root,"renewal"));
            await TestAutoRetry(Path.Combine(root,"retry"));
            Directory.CreateDirectory(root);
            var prefs = new Preferences(Path.Combine(root, "prefs.json"), @"Software\CodexSwitchFixture") { Notifications = false };
            var store = new Vault(Path.Combine(root, "vault"), Path.Combine(root, "home", "auth.json"));
            var a = Tests.Auth("a", "a", "1");
            var b = Tests.Auth("b", "b", "2");
            Vault.AtomicWrite(store.AuthPath, a);
            var first = store.Capture(true);
            var second = store.Save(b, "B");
            second.SubscriptionUntil = DateTimeOffset.UtcNow.AddDays(-1).ToString("o");
            var runtime = new FakeRuntime();
            var verifier = new SelectiveVerifier();
            var watch = new Stopwatch();
            long detected = 0;
            bool empty = false, offline = false, hold = false, depleted = false;
            var wait = new TaskCompletionSource<UsageSnapshot>();
            Func<byte[], CancellationToken, Task<UsageSnapshot>> usage = (data, token) =>
            {
                if (offline) throw new IOException();
                if (hold) return wait.Task;
                bool active = Identity.Read(data).Id == first.Id;
                if (empty && active && detected == 0) detected = watch.ElapsedMilliseconds;
                if (depleted) return Task.FromResult(Snapshot(1, 100, true));
                return Task.FromResult(Snapshot(active ? (empty ? 100 : 98) : 99, 0, active && empty));
            };
            var controller = new Controller(Program.LoadWindow(), prefs, usage, runtime, verifier);
            controller.vault = store;
            controller.loading = false;
            controller.installation = new Installation();
            controller.SyncCore(false);
            TestAnnouncements(controller, root);
            Check(!prefs.AutoSwitch, "default off");
            foreach (var language in new[] { "ru", "en" })
            foreach (bool light in new[] { false, true })
            {
                Language.Set(language, false);
                Theme.Set(controller.window, light, false, false);
                Check(controller.settingsView.LayoutFits(), "settings layout " + language + (light ? " light" : " dark"));
            }
            controller.settingsView.AutoChanged(true);
            Check(controller.modal == "auto" && !prefs.AutoSwitch, "warning before first activation");
            controller.Cancel();
            Check(!prefs.AutoSwitch && !prefs.AutoWarned, "cancel warning keeps automation off");
            controller.settingsView.AutoChanged(true);
            controller.Accept();
            Check(Identity.Json.Deserialize<Preferences>(File.ReadAllText(Path.Combine(root, "prefs.json"))).AutoSwitch && !controller.auto.Initial, "enabled preference saved and best active retained");
            controller.auto.Samples.Remove(second.Id);
            watch.Start();
            empty = true;
            while (runtime.Starts == 0 && watch.ElapsedMilliseconds < 17000) await Task.Delay(50);
            Check(!controller.window.IsVisible && detected >= 4500 && detected < 9000 && store.CurrentId() == second.Id && runtime.Starts == 1 && verifier.Calls == 1, "hidden WPF window rechecks missing backup and switches via verified runtime");
            Console.WriteLine("Simulated exhaustion to active probe: " + detected + " ms; switch observed: " + watch.ElapsedMilliseconds + " ms");
            controller.auto.Due = DateTimeOffset.MinValue;
            controller.auto.Samples.Remove(second.Id);
            offline = true;
            await controller.Monitor();
            Check(runtime.Starts == 1 && store.CurrentId() == second.Id, "offline leaves active auth intact");
            offline = false;
            controller.auto.Due = DateTimeOffset.MinValue;
            hold = true;
            var pending = controller.Monitor();
            controller.SetAuto(false);
            wait.SetResult(Snapshot(0, 100, true));
            await pending;
            Check(!controller.autoTimer.IsEnabled && runtime.Starts == 1 && store.CurrentId() == second.Id, "disable during pending check");
            hold = false;
            depleted = true;
            controller.settingsView.AutoChanged(true);
            Check(controller.modal == null && prefs.AutoSwitch, "accepted warning is not repeated");
            Check(controller.auto.Notified && runtime.Starts == 1 && store.CurrentId() == second.Id, "all exhausted keep authorization and latch a single notice");
            await controller.RefreshUsage(true);
            Check(controller.auto.Notified && runtime.Starts == 1, "repeated exhausted checks preserve the notification latch");
            depleted = false;
            await controller.RefreshUsage(true);
            Check(!controller.auto.Notified && runtime.Starts == 1 && store.CurrentId() == second.Id, "current quota recovery clears notice without restarting Codex");
            var third = store.Save(Tests.Auth("c", "c", "3"), "C");
            var fourth = store.Save(Tests.Auth("d", "d", "4"), "D");
            third.SubscriptionUntil = DateTimeOffset.UtcNow.AddDays(1).ToString("o");
            fourth.SubscriptionUntil = DateTimeOffset.UtcNow.AddDays(2).ToString("o");
            await controller.RefreshUsage(true);
            Check(runtime.Starts == 1 && store.CurrentId() == second.Id, "new higher priority account cannot displace an available active account");
            verifier.Rejected = third.Id;
            controller.SetAuto(false);
            controller.SetAuto(true);
            Check(runtime.Starts == 2 && store.CurrentId() == fourth.Id && verifier.Calls == 3, "initial priority skips revoked auth and starts the next verified candidate");
            controller.SetAuto(false);
            runtime.IsRunning = false;
            Check(TestsFail(() => new Switcher(store, runtime).Select(first.Id, false, () => true).GetAwaiter().GetResult()) && runtime.Starts == 2, "closed Codex stays closed");
        }

        static bool TestsFail(Action action) { try { action(); return false; } catch (OperationCanceledException) { return true; } }
    }
}
