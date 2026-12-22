// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CodexSwitch;

sealed class FakeRuntime : IRuntime
{
    public bool IsRunning = true;
    public bool CannotStop;
    public bool CannotStart;
    public int Stops;
    public int Starts;
    public bool Running() { return IsRunning; }
    public Task Stop() { Stops++; if (!CannotStop) IsRunning = false; return Task.FromResult(true); }
    public Task Start() { Starts++; if (CannotStart) throw new InvalidOperationException("simulated launch failure"); IsRunning = true; return Task.FromResult(true); }
}

sealed class FakeAuthVerifier : IAuthVerifier
{
    public bool Reject;
    public int Calls;
    public byte[] Result;
    public Task<byte[]> Verify(byte[] credentials)
    {
        Calls++;
        if (Reject) throw new SignInRequiredException();
        return Task.FromResult((byte[])Result.Clone());
    }
}

static class Tests
{
    static int count;
    static void Check(bool test, string label) { if (!test) throw new Exception("FAIL: " + label); count++; Console.WriteLine("PASS: " + label); }
    internal static byte[] Auth(string account, string user, string marker)
    {
        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"sub\":\"" + user + "\",\"email\":\"" + user + "@example.com\",\"https://api.openai.com/auth\":{\"chatgpt_plan_type\":\"pro\"}}" )).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return Encoding.UTF8.GetBytes("{\"auth_mode\":\"chatgpt\",\"tokens\":{\"id_token\":\"e30." + payload + ".sig\",\"account_id\":\"" + account + "\",\"access_token\":\"TEST_ACCESS_" + marker + "\",\"refresh_token\":\"TEST_REFRESH_" + marker + "\"}}");
    }
    static bool Same(byte[] a, byte[] b) { return a.SequenceEqual(b); }
    static bool Fails(Action action) { try { action(); return false; } catch { return true; } }
    public static int Main(string[] args)
    {
        try
        {
            var root = Path.GetFullPath(args[0]);
            Directory.CreateDirectory(root);
            var authPath = Path.Combine(root, "codex", "auth.json");
            var vault = new Vault(Path.Combine(root, "vault"), authPath);
            var a = Auth("account-a", "user-a", "A1");
            var freshA = Auth("account-a", "user-a", "A2");
            var b = Auth("account-b", "user-b", "B1");
            var secondWorkspace = Auth("account-c", "user-a", "C1");
            Vault.AtomicWrite(authPath, a);
            var savedA = vault.Capture(true);
            var savedB = vault.Save(b, "Рабочий");
            Check(vault.Accounts.Count == 2 && vault.CurrentId() == savedA.Id, "capture does not switch active account");
            Check(!Directory.GetFiles(vault.Root).Any(f => Encoding.UTF8.GetString(File.ReadAllBytes(f)).Contains("TEST_ACCESS_")), "vault contains no plaintext access tokens");
            Check(!File.ReadAllText(Path.Combine(vault.Root, "accounts.json")).Contains("refresh_token"), "metadata contains no credentials");
            Check(Same(vault.Load(savedA.Id), a), "DPAPI round-trip");
            var now = new DateTimeOffset(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
            var plus = new Account { Plan = "plus", SubscriptionUntil = now.AddDays(3).ToString("o") };
            Check(plus.HasPaidBadge && plus.PlanColor == "#78BFFF" && plus.SubscriptionDescription(now).Contains("3 дня"), "Plus badge and subscription days use paid-period date");
            var pro = new Account { Plan = "pro" };
            var business = new Account { Plan = "TEAM", SubscriptionUntil = now.AddDays(3).ToString("o") };
            Check(business.PlanTitle == "Business" && business.HasPaidBadge && business.SubscriptionDescription(now).Contains("3 дня"), "Business and legacy Team show the billing date when present");
            business.Plan = "business";
            business.SubscriptionUntil = null;
            Check(business.Meters[0].Value == Language.Text("Дата недоступна") && !business.Meters[0].Known, "Business without a billing date shows an unavailable state");
            Check(pro.HasPaidBadge && pro.PlanColor == "#EBC56B", "Pro badge is gold");
            var free = new Account { Plan = "free", SubscriptionUntil = now.AddDays(3).ToString("o") };
            Check(!free.HasPaidBadge && free.PlanColor == "#FFFFFF" && free.SubscriptionDescription(now) == "", "Free has no paid badge or expiry text");
            Check(pro.SubscriptionDescription(now) == "" && String.IsNullOrEmpty(Identity.Read(a).SubscriptionUntil), "missing billing date is never inferred from token lifetime");
            savedA.EmailHidden = true; savedA.Active = true; vault.SaveIndex();
            Check(savedA.Active && new Vault(vault.Root, authPath).Accounts.First(x => x.Id == savedA.Id).EmailHidden, "email privacy persists without resetting active UI state");
            Check(ProfileService.AllowedImage(new Uri("https://cdn.auth0.com/avatars/a.png")) && !ProfileService.AllowedImage(new Uri("http://chatgpt.com/a")) && !ProfileService.AllowedImage(new Uri("https://localhost/a")) && !ProfileService.AllowedImage(new Uri("https://chatgpt.com.evil.test/a")), "avatar downloads only use trusted HTTPS image hosts");
            var usage = ProfileService.ParseUsage("{\"plan_type\":\"plus\",\"rate_limit\":{\"primary_window\":{\"used_percent\":24,\"limit_window_seconds\":18000,\"reset_after_seconds\":3600},\"secondary_window\":{\"used_percent\":100,\"limit_window_seconds\":604800,\"reset_at\":" + now.AddDays(2).ToUnixTimeSeconds() + "}}}", now);
            Check(usage.Windows.Count == 2 && usage.Plan == "plus" && usage.Windows[0].ToMeter(now, now.ToString("o"), null).Fraction == 0.76 && usage.Windows[1].ToMeter(now, now.ToString("o"), null).Fraction == 0, "usage meters show remaining capacity, including exhausted limits");
            Check(usage.Windows[0].ResetAt == now.AddHours(1).ToUnixTimeSeconds() && usage.Windows[0].ToMeter(now, now.ToString("o"), null).Hint.Contains("1 ч"), "relative reset time uses response timestamp");
            var single = ProfileService.ParseUsage("{\"rate_limit\":{\"primary_window\":{\"used_percent\":0,\"limit_window_seconds\":604800},\"secondary_window\":null}}", now);
            foreach (var resetCount in new[] { 0, 2 })
                Check(ProfileService.ParseUsage("{\"rate_limit_reset_credits\":{\"available_count\":" + resetCount + "}}", now).AvailableResets == resetCount, "reads available reset count " + resetCount);
            Check(single.AvailableResets == null && ProfileService.ParseUsage("{\"rate_limit_reset_credits\":{\"available_count\":-1}}", now).AvailableResets == null, "missing or invalid reset count stays unknown");
            Check(single.Windows.Count == 1 && single.Windows[0].ToMeter(now, now.ToString("o"), null).Title == "Неделя" && single.Windows[0].ToMeter(now, now.ToString("o"), null).Fraction == 1, "a single weekly primary window is not mislabeled as five hours");
            Check(ProfileService.ParseUsage("{\"rate_limit\":{\"primary_window\":{\"limit_window_seconds\":18000},\"secondary_window\":{\"used_percent\":-3}}}", now).Windows.Count == 0, "missing or invalid usage never becomes a fabricated full allowance");
            var extra = ProfileService.ParseUsage("{\"additional_rate_limits\":[{\"limit_name\":\"Spark\",\"rate_limit\":{\"primary_window\":{\"used_percent\":50,\"limit_window_seconds\":18000}}}]}", now);
            Check(extra.Windows.Count == 1 && extra.Windows[0].ToMeter(now, now.ToString("o"), null).Title.Contains("Spark"), "additional model limits retain their identity");
            Check(usage.Windows[0].ToMeter(now.AddHours(2), now.ToString("o"), null).Fraction == 0.76 && usage.Windows[0].ToMeter(now, now.ToString("o"), "Нет связи").Hint == "Данные устарели", "reset deadlines and network failures never fabricate new quota");
            Check(free.Meters.All(x => x.Title != "Подписка") && !free.Meters[0].Known, "Free and unavailable limits do not display invented subscription or usage");
            savedA.Note = "Локальная заметка\nВторая строка"; savedA.Limits = usage.Windows; savedA.UsageCheckedAt = now.ToString("o"); vault.SaveIndex();
            var persisted = new Vault(vault.Root, authPath).Accounts.First(x => x.Id == savedA.Id);
            Check(persisted.Note == savedA.Note && persisted.Limits.Count == 2 && persisted.Limits[0].UsedPercent == 24, "notes and usage snapshot persist across restart");
            vault.Save(freshA, null);
            Check(savedA.Note == persisted.Note && savedA.Limits.Count == 2, "saving refreshed credentials preserves notes and usage");
            var previousWindows = new System.Collections.Generic.List<UsageWindow> {
                new UsageWindow { WindowSeconds = 18000, UsedPercent = 100, ResetAt = now.AddSeconds(-5).ToUnixTimeSeconds() },
                new UsageWindow { WindowSeconds = 604800, UsedPercent = 60, ResetAt = now.AddSeconds(-5).ToUnixTimeSeconds() }
            };
            var restoredWindows = new System.Collections.Generic.List<UsageWindow> {
                new UsageWindow { WindowSeconds = 18000, UsedPercent = 0, ResetAt = now.AddHours(5).ToUnixTimeSeconds() },
                new UsageWindow { WindowSeconds = 604800, UsedPercent = 0, ResetAt = now.AddDays(7).ToUnixTimeSeconds() }
            };
            var watched = new Account { Id = "notification-test", Label = "Личный & <work>", Plan = "plus", Limits = previousWindows };
            NotificationPolicy.Observe(watched, new UsageSnapshot { Plan = "plus", Windows = restoredWindows }, now);
            Check(watched.PendingNotifications.Count == 2 && watched.PendingNotifications[0].Body == "Ваш 5 часовой лимит на аккаунте Личный & <work> был восстановлен" && watched.PendingNotifications[1].Body.Contains("Ваш недельный лимит"), "confirmed resets queue the requested five-hour and weekly messages");
            var reloadedWatch = Identity.Json.Deserialize<Account>(Identity.Json.Serialize(watched));
            reloadedWatch.PendingNotifications.Clear();
            NotificationPolicy.Observe(reloadedWatch, new UsageSnapshot { Plan = "plus", Windows = restoredWindows }, now.AddMinutes(1));
            Check(reloadedWatch.PendingNotifications.Count == 0, "persisted reset markers prevent duplicate notifications after restart");
            var premature = new Account { Id = "premature", Label = "Test", Plan = "plus", Limits = new System.Collections.Generic.List<UsageWindow> { new UsageWindow { WindowSeconds = 18000, UsedPercent = 50, ResetAt = now.AddHours(1).ToUnixTimeSeconds() } } };
            NotificationPolicy.Observe(premature, new UsageSnapshot { Plan = "plus", Windows = restoredWindows }, now);
            Check(premature.PendingNotifications == null, "a percentage change before the reset deadline does not announce a reset");
            var exhausted = new Account { Id = "early", Label = "Test", Plan = "plus", Limits = new System.Collections.Generic.List<UsageWindow> { new UsageWindow { WindowSeconds = 18000, UsedPercent = 100, ResetAt = now.AddHours(1).ToUnixTimeSeconds() } } };
            NotificationPolicy.Observe(exhausted, new UsageSnapshot { Plan = "plus", Windows = restoredWindows }, now);
            Check(exhausted.PendingNotifications.Count == 1, "regained capacity after an exhausted limit is detected even after an early reset");
            var firstSnapshot = new Account { Id = "new", Label = "Test", Plan = "free" };
            NotificationPolicy.Observe(firstSnapshot, new UsageSnapshot { Plan = "plus", Windows = restoredWindows }, now);
            Check(firstSnapshot.PendingNotifications == null, "first quota snapshot does not invent a recovery event");
            var oldReset = new Account { Id = "old", Label = "Test", Plan = "plus", Limits = new System.Collections.Generic.List<UsageWindow> { new UsageWindow { WindowSeconds = 18000, UsedPercent = 100, ResetAt = now.AddDays(-3).ToUnixTimeSeconds() } } };
            NotificationPolicy.Observe(oldReset, new UsageSnapshot { Plan = "plus", Windows = restoredWindows }, now);
            Check(oldReset.PendingNotifications == null, "old snapshots do not flood the user with historic resets");
            var subscription = new Account { Id = "subscription", Label = "Рабочий", Plan = "plus", SubscriptionUntil = now.AddDays(-1).ToString("o") };
            NotificationPolicy.Observe(subscription, new UsageSnapshot { Plan = "plus", Windows = restoredWindows }, now);
            Check(subscription.PendingNotifications == null, "elapsed billing period does not falsely announce expiry while the server confirms Plus");
            NotificationPolicy.Observe(subscription, new UsageSnapshot { Plan = "", Windows = restoredWindows }, now);
            Check(subscription.PendingNotifications == null && subscription.Notifications.SubscriptionArmed, "missing plan information is not treated as subscription expiry");
            NotificationPolicy.Observe(subscription, new UsageSnapshot { Plan = "pro", Windows = restoredWindows }, now);
            Check(subscription.PendingNotifications == null, "Plus-to-Pro changes do not announce expiry");
            NotificationPolicy.Observe(subscription, new UsageSnapshot { Plan = "free", Windows = restoredWindows }, now);
            Check(subscription.PendingNotifications.Count == 1 && subscription.PendingNotifications[0].Body == "Ваша подписка Pro на аккаунте Рабочий истекла", "confirmed paid-to-Free transition uses the correct plan and account name");
            NotificationPolicy.Observe(subscription, new UsageSnapshot { Plan = "free", Windows = restoredWindows }, now.AddMinutes(5));
            Check(subscription.PendingNotifications.Count == 1, "a stale paid claim cannot rearm repeated Free notifications");
            NotificationPolicy.Observe(subscription, new UsageSnapshot { Plan = "plus", Windows = restoredWindows }, now.AddDays(1));
            NotificationPolicy.Observe(subscription, new UsageSnapshot { Plan = "free", Windows = restoredWindows }, now.AddDays(2));
            Check(subscription.PendingNotifications.Count == 2 && subscription.PendingNotifications[1].Body.Contains("подписка Plus"), "a new paid subscription rearms its own expiry event");
            var toastXml = new System.Xml.XmlDocument(); toastXml.LoadXml(WindowsNotifications.Xml(watched.PendingNotifications[0]));
            Check(toastXml.SelectNodes("/toast/visual/binding/text").Count == 2 && toastXml.SelectSingleNode("/toast/visual/binding/text[1]").InnerText == "Codex Switch" && toastXml.SelectSingleNode("/toast/visual/binding/text[2]").InnerText == watched.PendingNotifications[0].Body, "Windows toast XML preserves requested text and safely escapes account names");
            Check(vault.Accounts.Count == 2 && Same(vault.Load(savedA.Id), freshA), "same identity updates existing entry");
            var savedC = vault.Save(secondWorkspace, null);
            Check(vault.Accounts.Count == 3 && savedC.Id != savedA.Id, "workspaces with same user remain distinct");
            Check(Fails(() => vault.Load("../escape")), "reject path traversal");
            Check(Fails(() => vault.Save(Encoding.UTF8.GetBytes("{\"auth_mode\":\"apikey\"}"), null)) && vault.Accounts.Count == 3, "reject invalid credential without metadata mutation");
            var runtime = new FakeRuntime();
            Vault.AtomicWrite(authPath, freshA);
            new Switcher(vault, runtime).Select(savedB.Id, false).GetAwaiter().GetResult();
            Check(vault.CurrentId() == savedB.Id && runtime.Stops == 1 && runtime.Starts == 1, "switch writes target after stop and starts app");
            Check(Same(vault.Recovery(), freshA), "backup preserves latest active credentials");
            new Switcher(vault, runtime).Select(savedA.Id, false).GetAwaiter().GetResult();
            Check(Same(File.ReadAllBytes(authPath), freshA), "switch back keeps refreshed source token");
            Check(Same(vault.Recovery(), b), "backup rotates to previous session");
            new Switcher(vault, runtime).Select(null, true).GetAwaiter().GetResult();
            Check(vault.CurrentId() == savedB.Id && Same(vault.Recovery(), b), "restore uses encrypted previous session");
            Vault.AtomicWrite(authPath, freshA);
            runtime.CannotStart = true;
            Check(Fails(() => new Switcher(vault, runtime).Select(savedB.Id, false).GetAwaiter().GetResult()), "launch failure is reported");
            Check(Same(File.ReadAllBytes(authPath), freshA), "launch failure restores original auth atomically");
            runtime.CannotStart = false; runtime.CannotStop = true; runtime.IsRunning = true;
            Check(Fails(() => new Switcher(vault, runtime).Select(savedB.Id, false).GetAwaiter().GetResult()) && Same(File.ReadAllBytes(authPath), freshA), "refuse to replace auth while app remains open");
            runtime.CannotStop = false;
            var vaultPath = Path.Combine(vault.Root, savedB.Id + ".dpapi");
            var encryptedB = File.ReadAllBytes(vaultPath);
            File.WriteAllBytes(vaultPath, Encoding.UTF8.GetBytes("corrupt"));
            var oldStops = runtime.Stops;
            Check(Fails(() => new Switcher(vault, runtime).Select(savedB.Id, false).GetAwaiter().GetResult()) && oldStops == runtime.Stops, "corrupt target rejected before app closes");
            File.WriteAllBytes(vaultPath, encryptedB);
            vault.Remove(savedC);
            Check(vault.Accounts.Count == 2 && !File.Exists(Path.Combine(vault.Root, savedC.Id + ".dpapi")) && Same(File.ReadAllBytes(authPath), freshA), "remove does not sign out active app");
            var reopened = new Vault(vault.Root, authPath);
            Check(reopened.Accounts.Count == 2 && reopened.Accounts.Any(x => x.Label == "Рабочий"), "metadata survives reopening");
            var invalid = Encoding.UTF8.GetBytes("bad-data"); Vault.AtomicWrite(authPath, invalid);
            Check(Fails(() => new Switcher(reopened, new FakeRuntime()).Select(savedB.Id, false).GetAwaiter().GetResult()) && Same(File.ReadAllBytes(authPath), invalid), "unreadable active auth is never overwritten");
            Vault.AtomicWrite(authPath, freshA);
            new Switcher(reopened, new FakeRuntime()).Select(savedA.Id, false).GetAwaiter().GetResult();
            Check(Same(File.ReadAllBytes(authPath), freshA), "selecting current identity cannot restore stale token");
            var missingEntry = Path.Combine(reopened.Root, savedB.Id + ".dpapi");
            var savedEntryBytes = File.ReadAllBytes(missingEntry);
            File.Delete(missingEntry);
            reopened.ReadSavedDetails();
            Check(reopened.Accounts.Count == 2, "missing credential does not hide or delete the account list");
            File.WriteAllBytes(missingEntry, savedEntryBytes);
            Check(new Vault(reopened.Root, authPath).Accounts.Count == 2, "missing-entry startup preserves persisted metadata");
            var installation = Installation.Find().GetAwaiter().GetResult();
            Check(File.Exists(installation.Exe) && File.Exists(installation.Cli) && installation.AppId.EndsWith("!App"), "detect installed Microsoft Store app and official login binary");
            installation.Running(); Check(true, "query running Codex without closing it");
            var checking = new FakeAuthVerifier { Reject = true };
            var safeRuntime = new FakeRuntime();
            Check(Fails(() => new Switcher(reopened, safeRuntime, checking).Select(savedB.Id, false).GetAwaiter().GetResult()) && safeRuntime.Stops == 0 && safeRuntime.Starts == 0 && Same(File.ReadAllBytes(authPath), freshA), "revoked target rejected before Codex is closed or auth is replaced");
            checking.Reject = false; checking.Result = freshA;
            Check(Fails(() => new Switcher(reopened, safeRuntime, checking).Select(savedB.Id, false).GetAwaiter().GetResult()) && safeRuntime.Stops == 0 && Same(reopened.Load(savedB.Id), b), "verifier identity mismatch preserves current session and saved target");
            var refreshedB = Auth("account-b", "user-b", "B2");
            checking.Result = refreshedB;
            new Switcher(reopened, safeRuntime, checking).Select(savedB.Id, false).GetAwaiter().GetResult();
            Check(Same(File.ReadAllBytes(authPath), refreshedB) && Same(reopened.Load(savedB.Id), refreshedB), "verified refreshed tokens are used and saved instead of stale target tokens");
            Check(Same(reopened.Recovery(), freshA), "preflight refresh does not replace previous-account recovery");
            int calls = checking.Calls;
            new Switcher(reopened, safeRuntime, checking).Select(savedB.Id, false).GetAwaiter().GetResult();
            Check(checking.Calls == calls, "selecting active account does not rotate its token in a second process");
            Vault.AtomicWrite(authPath, freshA);
            var failedStart = new FakeRuntime { CannotStart = true };
            Check(Fails(() => new Switcher(reopened, failedStart).Select(savedB.Id, false).GetAwaiter().GetResult()) && failedStart.Starts == 2 && Same(File.ReadAllBytes(authPath), freshA), "failed startup restores auth and attempts to reopen the previous Codex session");
            Check(OfficialAuthVerifier.Revoked("Your refresh token was revoked. Please log out and sign in again.") && OfficialAuthVerifier.Revoked("refresh_token_reused") && !OfficialAuthVerifier.Revoked("connection timed out"), "revoked sign-in is distinguished from a network failure");
            Console.WriteLine("TOTAL: " + count + " passed");
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex); return 1; }
    }
}
