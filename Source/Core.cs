// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CodexSwitch
{
    public sealed class Meter
    {
        public string Title { get; set; }
        public string Value { get; set; }
        public string Hint { get; set; }
        public string Tip { get; set; }
        public double Fraction { get; set; }
        public bool Known { get; set; }
    }

    public sealed class UsageWindow
    {
        public string Feature { get; set; }
        public double UsedPercent { get; set; }
        public long WindowSeconds { get; set; }
        public long ResetAt { get; set; }
        public Meter ToMeter(DateTimeOffset now, string checkedAt, string error)
        {
            var duration = WindowSeconds == 604800 ? Language.Text("Неделя") : WindowSeconds >= 86400 ? (WindowSeconds / 86400) + Language.Text(" дн.") : WindowSeconds >= 3600 ? (WindowSeconds / 3600) + Language.Text(" ч") : WindowSeconds > 0 ? (WindowSeconds / 60) + Language.Text(" мин") : Language.Text("Лимит Codex");
            double left = Math.Max(0, Math.Min(100, 100 - UsedPercent));
            DateTimeOffset reset = DateTimeOffset.MinValue;
            try { if (ResetAt > 0) reset = DateTimeOffset.FromUnixTimeSeconds(ResetAt); } catch (ArgumentOutOfRangeException) { }
            string hint = Language.Text("Сброс не указан");
            if (reset != DateTimeOffset.MinValue)
            {
                var remaining = reset - now;
                hint = remaining <= TimeSpan.Zero ? Language.Text("Ожидаем сброс") : Language.Text("Сброс через ") + (remaining.TotalDays >= 1 ? (int)remaining.TotalDays + Language.Text(" д ") + remaining.Hours + Language.Text(" ч") : remaining.TotalHours >= 1 ? (int)remaining.TotalHours + Language.Text(" ч ") + remaining.Minutes + Language.Text(" м") : Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes)) + Language.Text(" мин"));
            }
            DateTimeOffset fetched;
            string tip = DateTimeOffset.TryParse(checkedAt, out fetched) ? Language.Text("Обновлено ") + fetched.ToLocalTime().ToString("dd.MM HH:mm") : "";
            if (reset != DateTimeOffset.MinValue) tip += Language.Text("\nСброс ") + reset.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
            if (!String.IsNullOrEmpty(error)) { tip += "\n" + Language.Text(Language.Source(error)); hint = Language.Text("Данные устарели"); }
            else if (DateTimeOffset.TryParse(checkedAt, out fetched) && now - fetched > TimeSpan.FromMinutes(15)) hint = Language.Text("Данные устарели");
            return new Meter { Title = String.IsNullOrEmpty(Feature) ? duration : Feature + " · " + duration, Value = left.ToString("0.#", Language.Culture) + Language.Text("% осталось"), Hint = hint, Fraction = left / 100, Known = true, Tip = tip };
        }
    }

    public sealed class UsageSnapshot
    {
        public bool? Allowed, Reached;
        public List<UsageWindow> Main;
        public string Plan { get; set; }
        public int? AvailableResets { get; set; }
        public List<UsageWindow> Windows { get; set; }
    }

    public sealed class Notice
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Body { get; set; }
        public string CreatedAt { get; set; }
    }

    public sealed class NotificationState
    {
        public long FiveHourCycle { get; set; }
        public long WeeklyCycle { get; set; }
        public bool SubscriptionArmed { get; set; }
        public int SubscriptionCycle { get; set; }
        public string PaidPlan { get; set; }
    }

    public static class NotificationPolicy
    {
        static bool Paid(string plan) { return !String.IsNullOrEmpty(plan) && (plan.Equals("plus", StringComparison.OrdinalIgnoreCase) || plan.StartsWith("pro", StringComparison.OrdinalIgnoreCase)); }
        static void Queue(Account account, string id, string body, DateTimeOffset now)
        {
            if (account.PendingNotifications == null) account.PendingNotifications = new List<Notice>();
            if (!account.PendingNotifications.Any(n => n.Id == id)) account.PendingNotifications.Add(new Notice { Id = id, Body = body, CreatedAt = now.ToString("o") });
        }
        public static void Observe(Account account, UsageSnapshot incoming, DateTimeOffset now)
        {
            if (account.Notifications == null) account.Notifications = new NotificationState { SubscriptionArmed = Paid(account.Plan), SubscriptionCycle = Paid(account.Plan) ? 1 : 0, PaidPlan = account.PlanTitle };
            var state = account.Notifications;
            foreach (long seconds in new long[] { 18000, 604800 })
            {
                var previous = account.Limits == null ? null : account.Limits.FirstOrDefault(w => w.WindowSeconds == seconds && String.IsNullOrEmpty(w.Feature));
                var current = incoming.Windows == null ? null : incoming.Windows.FirstOrDefault(w => w.WindowSeconds == seconds && String.IsNullOrEmpty(w.Feature));
                if (previous == null || current == null || previous.ResetAt <= 0 || previous.UsedPercent <= 0 || current.UsedPercent >= 100) continue;
                long nowSeconds = now.ToUnixTimeSeconds();
                bool recovered = previous.UsedPercent >= 100 && current.UsedPercent < 100;
                bool rolledOver = nowSeconds >= previous.ResetAt && (current.ResetAt > previous.ResetAt || current.UsedPercent < previous.UsedPercent);
                if (!recovered && !rolledOver) continue;
                if (nowSeconds - previous.ResetAt > 86400) continue;
                long notified = seconds == 18000 ? state.FiveHourCycle : state.WeeklyCycle;
                if (notified == previous.ResetAt) continue;
                string label = seconds == 18000 ? Language.Text("5 часовой") : Language.Text("недельный");
                Queue(account, account.Id + ":limit:" + seconds + ":" + previous.ResetAt, Language.Text("Ваш ") + label + Language.Text(" лимит на аккаунте ") + account.Label + Language.Text(" был восстановлен"), now);
                if (seconds == 18000) state.FiveHourCycle = previous.ResetAt; else state.WeeklyCycle = previous.ResetAt;
            }
            if (Paid(incoming.Plan))
            {
                if (!state.SubscriptionArmed) state.SubscriptionCycle++;
                state.SubscriptionArmed = true;
                state.PaidPlan = incoming.Plan.StartsWith("pro", StringComparison.OrdinalIgnoreCase) ? "Pro" : "Plus";
            }
            else if (String.Equals(incoming.Plan, "free", StringComparison.OrdinalIgnoreCase) && state.SubscriptionArmed)
            {
                Queue(account, account.Id + ":subscription:" + state.SubscriptionCycle, Language.Text("Ваша подписка ") + state.PaidPlan + Language.Text(" на аккаунте ") + account.Label + Language.Text(" истекла"), now);
                state.SubscriptionArmed = false;
            }
        }
    }

    public sealed class Account : INotifyPropertyChanged
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public string Email { get; set; }
        public string Plan { get; set; }
        public string SavedAt { get; set; }
        public string SubscriptionUntil { get; set; }
        public string SubscriptionCheckedAt { get; set; }
        public string AvatarPath { get; set; }
        public string ProfileCheckedAt { get; set; }
        public string Note { get; set; }
        public List<UsageWindow> Limits { get; set; }
        public string UsageCheckedAt { get; set; }
        public int? AvailableResets { get; set; }
        [ScriptIgnore]
        public string ResetCountText
        {
            get { return Language.Text("Сбросы: ") + (AvailableResets.HasValue ? AvailableResets.Value.ToString(Language.Culture) : "—"); }
        }
        public NotificationState Notifications { get; set; }
        public List<Notice> PendingNotifications { get; set; }
        [ScriptIgnore]
        public string UsageError { get; set; }
        [ScriptIgnore]
        public string NoteText { get { return String.IsNullOrWhiteSpace(Note) ? Language.Text("Добавить заметку") : Note.Replace('\r', ' ').Replace('\n', ' '); } }
        [ScriptIgnore]
        public string NoteColor { get { return String.IsNullOrWhiteSpace(Note) ? "#777777" : "#C4C4C4"; } }
        [ScriptIgnore]
        public bool HasNote { get { return !String.IsNullOrWhiteSpace(Note); } }
        [ScriptIgnore]
        public List<Meter> Meters
        {
            get
            {
                var result = new List<Meter>();
                var now = DateTimeOffset.UtcNow;
                DateTimeOffset until;
                if (HasPaidBadge && DateTimeOffset.TryParse(SubscriptionUntil, out until))
                {
                    int days = Math.Max(0, (int)Math.Ceiling((until - now).TotalDays));
                    result.Add(new Meter { Title = Language.Text("Подписка"), Value = Days(days), Hint = Language.Text("До ") + until.ToLocalTime().ToString("d MMM", Language.Culture), Fraction = Math.Max(0, Math.Min(1, (until - now).TotalDays / 31)), Known = true, Tip = SubscriptionTip + Language.Text("\nШкала: 31 день. Конец текущего оплаченного периода.") });
                }
                else if (IsBusiness(Plan))
                    result.Add(new Meter { Title = Language.Text("Подписка"), Value = Language.Text("Дата недоступна"), Known = false });
                if (Limits != null && Limits.Count > 0) result.AddRange(Limits.Select(x => x.ToMeter(now, UsageCheckedAt, UsageError)));
                else result.Add(new Meter { Title = Language.Text("Лимиты Codex"), Value = String.IsNullOrEmpty(UsageError) ? Language.Text("Загрузка…") : Language.Text(Language.Source(UsageError)), Hint = "", Known = false, Tip = Language.Text("Обновить лимиты: кнопка ↻ или Ctrl+R") });
                return result;
            }
        }
        [ScriptIgnore]
        public int MeterColumns { get { return Math.Min(3, Meters.Count); } }
        public static string Days(int days)
        {
            if (Language.English) return days + (days == 1 ? " day" : " days");
            string word = days % 100 >= 11 && days % 100 <= 14 ? Language.Text("дней") : days % 10 == 1 ? Language.Text("день") : days % 10 >= 2 && days % 10 <= 4 ? Language.Text("дня") : Language.Text("дней");
            return days + " " + word;
        }
        bool emailHidden;
        public bool EmailHidden { get { return emailHidden; } set { if (emailHidden == value) return; emailHidden = value; Notify(); } }
        [ScriptIgnore]
        public bool HasAvatar { get { return !String.IsNullOrEmpty(AvatarPath) && File.Exists(AvatarPath); } }
        [ScriptIgnore]
        public string PlanTitle { get { return IsBusiness(Plan) ? "Business" : String.IsNullOrEmpty(Plan) ? "Free" : Plan.StartsWith("pro", StringComparison.OrdinalIgnoreCase) ? "Pro" : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Plan); } }
        public static bool IsBusiness(string plan)
        {
            return String.Equals(plan, "business", StringComparison.OrdinalIgnoreCase) || String.Equals(plan, "team", StringComparison.OrdinalIgnoreCase);
        }
        [ScriptIgnore]
        public bool HasPaidBadge { get { return IsBusiness(Plan) || PlanTitle == "Plus" || PlanTitle == "Pro"; } }
        [ScriptIgnore]
        public string PlanColor { get { return PlanTitle == "Pro" ? "#EBC56B" : PlanTitle == "Plus" ? "#78BFFF" : "#FFFFFF"; } }
        [ScriptIgnore]
        public string SubscriptionText { get { return SubscriptionDescription(DateTimeOffset.UtcNow); } }
        [ScriptIgnore]
        public string SubscriptionTip { get { DateTimeOffset checkedAt; return DateTimeOffset.TryParse(SubscriptionCheckedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out checkedAt) ? Language.Text("Данные подписки от ") + checkedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm") : Language.Text("Текущий оплаченный период"); } }
        public string SubscriptionDescription(DateTimeOffset now)
        {
            DateTimeOffset until;
            if (!HasPaidBadge || !DateTimeOffset.TryParse(SubscriptionUntil, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out until)) return "";
            var date = until.ToLocalTime().ToString("d MMMM", Language.Culture);
            if (until <= now) return Language.Text("Оплаченный период до ") + date;
            int days = (int)Math.Ceiling((until - now).TotalDays);
            string word = days % 100 >= 11 && days % 100 <= 14 ? Language.Text("дней") : days % 10 == 1 ? Language.Text("день") : days % 10 >= 2 && days % 10 <= 4 ? Language.Text("дня") : Language.Text("дней");
            return Language.Text("Ещё ") + Days(days) + Language.Text(" · до ") + date;
        }
        public event PropertyChangedEventHandler PropertyChanged;
        public void Notify() { var changed = PropertyChanged; if (changed != null) changed(this, new PropertyChangedEventArgs(null)); }
        [ScriptIgnore]
        public string Initial { get { return (String.IsNullOrWhiteSpace(Label) ? "C" : Label.Trim().Substring(0, 1)).ToUpperInvariant(); } }
        [ScriptIgnore]
        public bool Active { get; set; }
        [ScriptIgnore]
        public string State { get { return Active ? Language.Text("Сейчас") : PlanTitle; } }
        [ScriptIgnore]
        public string Action { get { return Active ? Language.Text("Открыть Codex") : Language.Text("Переключить"); } }
    }

    public sealed class Identity
    {
        public string Id;
        public string Email;
        public string Plan;
        public string SubscriptionUntil;
        public string SubscriptionCheckedAt;
        public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 1048576 };
        public static Dictionary<string, object> Map(object o) { return o as Dictionary<string, object> ?? new Dictionary<string, object>(); }
        public static string Text(Dictionary<string, object> o, string key) { object v; return o.TryGetValue(key, out v) ? v as string ?? "" : ""; }
        internal static string AccountKey(string account,string user)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(account + "\n" + user))).Replace("-", "").ToLowerInvariant();
        }
        public static Identity Read(byte[] bytes)
        {
            try
            {
                var a = Map(Json.DeserializeObject(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')));
                var t = Map(a.ContainsKey("tokens") ? a["tokens"] : null);
                if (Text(a, "auth_mode") != "chatgpt" || Text(t, "access_token").Length == 0 || Text(t, "refresh_token").Length == 0)
                    throw new Exception();
                var pieces = Text(t, "id_token").Split('.');
                if (pieces.Length != 3) throw new Exception();
                var body = pieces[1].Replace('-', '+').Replace('_', '/');
                body = body.PadRight((body.Length + 3) / 4 * 4, '=');
                var claims = Map(Json.DeserializeObject(Encoding.UTF8.GetString(Convert.FromBase64String(body))));
                var auth = Map(claims.ContainsKey("https://api.openai.com/auth") ? claims["https://api.openai.com/auth"] : null);
                var account = Text(t, "account_id");
                var user = Text(auth, "chatgpt_user_id");
                if (user.Length == 0) user = Text(claims, "sub");
                if (account.Length == 0 || user.Length == 0) throw new Exception();
                string id = AccountKey(account,user);
                return new Identity { Id = id, Email = Text(claims, "email"), Plan = Text(auth, "chatgpt_plan_type"), SubscriptionUntil = Text(auth, "chatgpt_subscription_active_until"), SubscriptionCheckedAt = Text(auth, "chatgpt_subscription_last_checked") };
            }
            catch { throw new InvalidOperationException(Language.Text("Не удалось прочитать вход ChatGPT. Войдите в Codex через ChatGPT и попробуйте снова.")); }
        }
    }

    public static class LocalFiles
    {
        static readonly object gate = new object();
        static readonly Dictionary<string, byte[]> settings = new Dictionary<string, byte[]>();
        static bool writing;
        static bool Busy(IOException ex) { int code = ex.HResult & 65535; return code == 32 || code == 33 || code == 80 || code == 183 || code == 1224 || ex is EndOfStreamException; }
        static T Retry<T>(string operation, Func<T> action)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return action(); }
                catch (IOException ex)
                {
                    if (attempt >= 5 || !Busy(ex)) { if (!(ex is FileNotFoundException) && !(ex is DirectoryNotFoundException)) LogFailure(operation, ex); throw; }
                    Thread.Sleep(20 * (attempt + 1));
                }
            }
        }
        public static byte[] ReadBytes(string path)
        {
            return Retry("read_" + Path.GetFileName(path), () =>
            {
                byte[] bytes = null;
                try
                {
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        bytes = new byte[checked((int)stream.Length)];
                        int offset = 0;
                        while (offset < bytes.Length)
                        {
                            int read = stream.Read(bytes, offset, bytes.Length - offset);
                            if (read == 0) throw new EndOfStreamException();
                            offset += read;
                        }
                        if (stream.Length != bytes.Length) throw new EndOfStreamException();
                        return bytes;
                    }
                }
                catch { if (bytes != null) Array.Clear(bytes, 0, bytes.Length); throw; }
            });
        }
        public static string ReadText(string path)
        {
            var bytes = ReadBytes(path);
            try { using (var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true)) return reader.ReadToEnd(); }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }
        public static void AtomicWrite(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                Retry("write_" + Path.GetFileName(path), () => { if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path); return true; });
            }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException ex) { LogFailure("cleanup_temp", ex); } }
        }
        public static void SaveSetting(string path, string value)
        {
            lock (gate)
            {
                settings[path] = Encoding.UTF8.GetBytes(value);
                if (writing) return;
                writing = true;
            }
            ThreadPool.QueueUserWorkItem(state =>
            {
                while (true)
                {
                    KeyValuePair<string, byte[]> entry;
                    lock (gate)
                    {
                        if (settings.Count == 0) { writing = false; Monitor.PulseAll(gate); return; }
                        entry = settings.First(); settings.Remove(entry.Key);
                    }
                    try { AtomicWrite(entry.Key, entry.Value); }
                    catch (Exception ex) { LogFailure("save_setting", ex); }
                }
            });
        }
        public static void FlushSettings(int milliseconds)
        {
            var watch = Stopwatch.StartNew();
            lock (gate) while (writing && watch.ElapsedMilliseconds < milliseconds) Monitor.Wait(gate, Math.Max(1, milliseconds - (int)watch.ElapsedMilliseconds));
        }
        public static void LogFailure(string operation, Exception ex)
        {
            try
            {
                var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexSwitch");
                Directory.CreateDirectory(root);
                var trace = new StackTrace(ex, false).GetFrames();
                var methods = trace == null ? "" : String.Join(" <- ", trace.Take(8).Select(x => x.GetMethod()).Select(x => x.DeclaringType.FullName + "." + x.Name));
                var path = Path.Combine(root, "switch.log");
                if (File.Exists(path) && new FileInfo(path).Length > 65536) File.Delete(path);
                File.AppendAllText(path, DateTime.UtcNow.ToString("o") + " " + operation + " " + ex.GetType().Name + " 0x" + ex.HResult.ToString("X8") + " " + methods + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    public sealed class Vault
    {
        public readonly string Root;
        public readonly string AuthPath;
        private readonly string index;
        private readonly string recovery;
        public List<Account> Accounts { get; private set; }
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("CodexSwitch.v1.Windows.CurrentUser");

        public Vault(string root, string authPath)
        {
            Root = Path.GetFullPath(root);
            AuthPath = Path.GetFullPath(authPath);
            Directory.CreateDirectory(Root);
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(true, false);
            var flags = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            security.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User, FileSystemRights.FullControl, flags, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, flags, PropagationFlags.None, AccessControlType.Allow));
            Directory.SetAccessControl(Root, security);
            index = Path.Combine(Root, "accounts.json");
            recovery = Path.Combine(Root, "previous.dpapi");
            if (File.Exists(index))
            {
                try { Accounts = Identity.Json.Deserialize<List<Account>>(LocalFiles.ReadText(index)); }
                catch { throw new InvalidOperationException(Language.Text("Повреждён список аккаунтов. Зашифрованные входы сохранены в папке данных.")); }
                if (Accounts == null || Accounts.Any(a => a == null || !ValidId(a.Id)) || Accounts.Select(a => a.Id).Distinct().Count() != Accounts.Count)
                    throw new InvalidOperationException(Language.Text("Неверный формат списка аккаунтов. Данные не изменены."));
            }
            else Accounts = new List<Account>();
        }

        static bool ValidId(string s) { return s != null && s.Length == 64 && s.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')); }
        string AccountPath(string id)
        {
            if (!ValidId(id)) throw new InvalidOperationException(Language.Text("Неверный идентификатор аккаунта."));
            return Path.Combine(Root, id + ".dpapi");
        }
        public static void AtomicWrite(string path, byte[] bytes)
        {
            LocalFiles.AtomicWrite(path, bytes);
        }
        public void SaveIndex()
        {
            AtomicWrite(index, Encoding.UTF8.GetBytes(Identity.Json.Serialize(Accounts)));
        }
        void Protect(string path, byte[] bytes)
        {
            var encrypted = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
            try { AtomicWrite(path, encrypted); } finally { Array.Clear(encrypted, 0, encrypted.Length); }
        }
        byte[] Unprotect(string path)
        {
            try { return ProtectedData.Unprotect(LocalFiles.ReadBytes(path), Entropy, DataProtectionScope.CurrentUser); }
            catch (CryptographicException) { throw new InvalidOperationException(Language.Text("Windows не смогла расшифровать вход. Откройте приложение под тем же пользователем Windows или добавьте аккаунт заново.")); }
        }
        public Account Save(byte[] bytes, string label)
        {
            var identity = Identity.Read(bytes);
            var account = Accounts.FirstOrDefault(a => a.Id == identity.Id);
            bool fresh = account == null;
            if (fresh) account = new Account { Id = identity.Id, Label = String.IsNullOrWhiteSpace(label) ? (identity.Email.Length > 0 ? identity.Email.Split('@')[0] : Language.Text("Аккаунт ") + (Accounts.Count + 1)) : label.Trim() };
            Protect(AccountPath(identity.Id), bytes);
            account.Email = identity.Email;
            account.Plan = identity.Plan;
            account.SubscriptionUntil = identity.SubscriptionUntil;
            account.SubscriptionCheckedAt = identity.SubscriptionCheckedAt;
            account.SavedAt = DateTime.UtcNow.ToString("o");
            if (fresh) Accounts.Add(account);
            SaveIndex();
            return account;
        }
        public void ReadSavedDetails()
        {
            foreach (var account in Accounts)
            {
                byte[] bytes = null;
                try
                {
                    RecoverSavedEntry(account.Id);
                    bytes = Load(account.Id);
                    var identity = Identity.Read(bytes);
                    account.Plan = identity.Plan;
                    account.SubscriptionUntil = identity.SubscriptionUntil;
                    account.SubscriptionCheckedAt = identity.SubscriptionCheckedAt;
                    account.Notify();
                }
                catch (InvalidOperationException) { Checkpoint("saved_entry_invalid"); }
                catch (IOException) { Checkpoint("saved_entry_unavailable"); }
                catch (UnauthorizedAccessException) { Checkpoint("saved_entry_denied"); }
                finally { if (bytes != null) Array.Clear(bytes, 0, bytes.Length); }
            }
            SaveIndex();
        }
        void RecoverSavedEntry(string id)
        {
            var destination = AccountPath(id);
            if (File.Exists(destination)) return;
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var packaged = Path.Combine(local, "Packages", "OpenAI.Codex_2p2nqsd0c76g0", "LocalCache", "Local", "CodexSwitch", id + ".dpapi");
            if (!File.Exists(packaged) || String.Equals(packaged, destination, StringComparison.OrdinalIgnoreCase)) return;
            byte[] encrypted = null, plain = null;
            try
            {
                encrypted = LocalFiles.ReadBytes(packaged);
                plain = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                if (Identity.Read(plain).Id != id) return;
                AtomicWrite(destination, encrypted);
                Checkpoint("saved_entry_recovered_from_package");
            }
            finally
            {
                if (encrypted != null) Array.Clear(encrypted, 0, encrypted.Length);
                if (plain != null) Array.Clear(plain, 0, plain.Length);
            }
        }
        public string CurrentId()
        {
            if (!File.Exists(AuthPath)) return null;
            var bytes = LocalFiles.ReadBytes(AuthPath);
            try { return Identity.Read(bytes).Id; }
            catch (InvalidOperationException) { return null; }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }
        public Account Capture(bool create)
        {
            if (!File.Exists(AuthPath)) return null;
            var bytes = LocalFiles.ReadBytes(AuthPath);
            try
            {
                var id = Identity.Read(bytes).Id;
                if (!create && !Accounts.Any(a => a.Id == id)) return null;
                return Save(bytes, null);
            }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }
        public byte[] Load(string id)
        {
            var bytes = Unprotect(AccountPath(id));
            try { if (Identity.Read(bytes).Id != id) throw new InvalidOperationException(Language.Text("Сохранённый вход принадлежит другому аккаунту.")); }
            catch { Array.Clear(bytes, 0, bytes.Length); throw; }
            return bytes;
        }
        public void Remove(Account account)
        {
            if (File.Exists(recovery))
            {
                byte[] backup = null;
                try { backup = Recovery(); if (Identity.Read(backup).Id == account.Id) File.Delete(recovery); }
                finally { if (backup != null) Array.Clear(backup, 0, backup.Length); }
            }
            Accounts.Remove(account);
            SaveIndex();
            File.Delete(AccountPath(account.Id));
            if (!String.IsNullOrEmpty(account.AvatarPath) && Path.GetDirectoryName(Path.GetFullPath(account.AvatarPath)) == Path.Combine(Root, "avatars")) File.Delete(account.AvatarPath);
        }
        public bool HasRecovery { get { return File.Exists(recovery); } }
        public void Checkpoint(string stage)
        {
            try
            {
                var path = Path.Combine(Root, "switch.log");
                if (File.Exists(path) && new FileInfo(path).Length > 65536) File.Delete(path);
                File.AppendAllText(path, DateTime.UtcNow.ToString("o") + " " + stage + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
        public void Backup(byte[] bytes) { Identity.Read(bytes); Protect(recovery, bytes); }
        public byte[] Recovery() { var b = Unprotect(recovery); try { Identity.Read(b); return b; } catch { Array.Clear(b, 0, b.Length); throw; } }
    }

    public interface IRuntime
    {
        Task Stop();
        Task Start();
        bool Running();
    }

    public sealed class Switcher
    {
        readonly Vault vault;
        readonly IRuntime runtime;
        readonly IAuthVerifier verifier;
        public Switcher(Vault vault, IRuntime runtime) : this(vault, runtime, null) { }
        public Switcher(Vault vault, IRuntime runtime, IAuthVerifier verifier) { this.vault = vault; this.runtime = runtime; this.verifier = verifier; }
        public async Task Select(string id, bool restore, Func<bool> commit = null, bool requireLive = false)
        {
            var target = restore ? vault.Recovery() : vault.Load(id);
            byte[] previous = null;
            bool written = false;
            try
            {
                Exception failure = null;
                try
                {
                vault.Checkpoint("switch_started");
                if (verifier != null && vault.CurrentId() != Identity.Read(target).Id)
                {
                    vault.Checkpoint("target_auth_check_started");
                    var verified = await verifier.Verify(target);
                    if (Identity.Read(verified).Id != Identity.Read(target).Id) { Array.Clear(verified, 0, verified.Length); throw new InvalidOperationException(Language.Text("Проверка вернула другой аккаунт. Переключение отменено, текущий Codex не закрыт.")); }
                    Array.Clear(target, 0, target.Length);
                    target = verified;
                    vault.Save(target, null);
                    vault.Checkpoint("target_auth_check_passed");
                }
                if (commit != null && (!runtime.Running() || !commit())) throw new OperationCanceledException();
                if (runtime is Installation && File.Exists(vault.AuthPath) && await LiveSwitch.Apply(vault, target, restore)) return;
                if (requireLive) throw new InvalidOperationException(Language.Text("Связь с Codex потеряна. Повтори переключение."));
                if (!restore && File.Exists(vault.AuthPath))
                {
                    var earlyBackup = LocalFiles.ReadBytes(vault.AuthPath);
                    try { vault.Backup(earlyBackup); }
                    finally { Array.Clear(earlyBackup, 0, earlyBackup.Length); }
                }
                await runtime.Stop();
                vault.Checkpoint("codex_stopped");
                if (runtime.Running()) throw new InvalidOperationException(Language.Text("Codex ещё открыт. Закройте его и повторите переключение."));
                if (File.Exists(vault.AuthPath))
                {
                    previous = LocalFiles.ReadBytes(vault.AuthPath);
                    try { vault.Save(previous, null); if (!restore) vault.Backup(previous); }
                    catch (InvalidOperationException) { throw new InvalidOperationException(Language.Text("Текущий вход не удалось сохранить. Переключение отменено.")); }
                }
                if (!restore && vault.CurrentId() == id)
                {
                    Array.Clear(target, 0, target.Length);
                    target = vault.Load(id);
                }
                if (runtime.Running()) throw new InvalidOperationException(Language.Text("Codex снова открылся. Повторите переключение после его закрытия."));
                Vault.AtomicWrite(vault.AuthPath, target);
                written = true;
                vault.Checkpoint("auth_replaced");
                await runtime.Start();
                if (vault.CurrentId() != Identity.Read(target).Id) throw new InvalidOperationException(Language.Text("После запуска Codex выбранный вход изменился. Предыдущий вход будет восстановлен."));
                vault.Capture(false);
                vault.Checkpoint("codex_started_with_selected_auth_file");
                }
                catch (Exception ex) { failure = ex; }
                if (failure != null)
                {
                    vault.Checkpoint("switch_failed_" + failure.GetType().Name);
                    var nativeFailure = failure as System.ComponentModel.Win32Exception ?? failure.InnerException as System.ComponentModel.Win32Exception;
                    if (nativeFailure != null) vault.Checkpoint("windows_error_" + nativeFailure.NativeErrorCode);
                    if (failure.StackTrace != null) vault.Checkpoint(failure.StackTrace);
                    if (written)
                    {
                        await runtime.Stop();
                        if (runtime.Running()) throw new InvalidOperationException(Language.Text("Codex не удалось запустить или закрыть. Предыдущий вход сохранён: используйте «Вернуть предыдущий вход» после закрытия Codex."));
                        if (previous != null) Vault.AtomicWrite(vault.AuthPath, previous);
                        else File.Delete(vault.AuthPath);
                        vault.Checkpoint("previous_auth_restored");
                        if (previous != null) { try { await runtime.Start(); vault.Checkpoint("previous_codex_reopened"); } catch { vault.Checkpoint("previous_codex_reopen_failed"); } }
                    }
                    throw failure;
                }
            }
            finally
            {
                Array.Clear(target, 0, target.Length);
                if (previous != null) Array.Clear(previous, 0, previous.Length);
            }
        }
    }

    public sealed class Installation : IRuntime
    {
        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] class ActivationManager { }
        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        interface IActivationManager
        {
            [System.Runtime.InteropServices.PreserveSig] int ActivateApplication([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string appId, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string arguments, uint options, out uint processId);
        }
        public string Exe;
        public string Cli;
        public string AppId;
        public string Version;
        public Action<string> Trace;
        void Log(string stage) { if (Trace != null) Trace(stage); }
        static ProcessStartInfo Hidden(string file, string args)
        { return new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardOutput = true, RedirectStandardError = true }; }
        public static async Task<Installation> Find()
        {
            return await Task.Run(() =>
            {
                var command = "$p=Get-AppxPackage -Name OpenAI.Codex | Sort-Object Version -Descending | Select-Object -First 1; if($p){@{path=$p.InstallLocation;family=$p.PackageFamilyName;version=$p.Version.ToString()}|ConvertTo-Json -Compress}";
                var start = Hidden("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(command)));
                using (var process = Process.Start(start))
                {
                    var output = process.StandardOutput.ReadToEndAsync();
                    var error = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(15000)) { process.Kill(); throw new InvalidOperationException(Language.Text("Windows слишком долго ищет Codex. Попробуйте обновить список.")); }
                    Task.WaitAll(output, error);
                    var map = Identity.Map(Identity.Json.DeserializeObject(output.Result));
                    var root = Identity.Text(map, "path");
                    if (root.Length == 0) throw new InvalidOperationException(Language.Text("Не найден установленный Codex из Microsoft Store."));
                    var exe = Path.Combine(root, "app", "ChatGPT.exe");
                    if (!File.Exists(exe)) throw new InvalidOperationException(Language.Text("Не найден файл запуска Codex."));
                    var cliRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI", "Codex", "bin");
                    var candidates = Directory.Exists(cliRoot) ? Directory.GetFiles(cliRoot, "codex.exe", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).ToArray() : new string[0];
                    var bundled = Path.Combine(root, "app", "resources", "codex.exe");
                    var cli = File.Exists(bundled) ? bundled : candidates.FirstOrDefault();
                    if (!File.Exists(cli)) throw new InvalidOperationException(Language.Text("Не найден модуль входа Codex."));
                    return new Installation { Exe = exe, Cli = cli, AppId = Identity.Text(map, "family") + "!App", Version = Identity.Text(map, "version") };
                }
            });
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int id);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        internal static string ProcessPath(Process process)
        {
            var handle = OpenProcess(0x1000, false, process.Id);
            if (handle == IntPtr.Zero) throw new Win32Exception();
            try
            {
                int size = 32768; var name = new StringBuilder(size);
                if (!QueryFullProcessImageName(handle, 0, name, ref size)) throw new Win32Exception();
                return name.ToString();
            }
            finally { CloseHandle(handle); }
        }
        List<int> Roots()
        {
            var ids = new HashSet<int>();
            foreach (var p in Process.GetProcessesByName("ChatGPT"))
                using (p)
                {
                    try { if (String.Equals(ProcessPath(p), Exe, StringComparison.OrdinalIgnoreCase)) ids.Add(p.Id); }
                    catch (System.ComponentModel.Win32Exception ex) { if (!Exited(p)) throw new InvalidOperationException(Language.Text("Windows не разрешила проверить процесс Codex (код ") + ex.NativeErrorCode + Language.Text("). Закройте Codex вручную и повторите действие."), ex); }
                    catch (InvalidOperationException) { if (!p.HasExited) throw; }
                }
            var parents = new Dictionary<int, int>();
            using (var query = new ManagementObjectSearcher("SELECT ProcessId, ParentProcessId FROM Win32_Process WHERE Name = 'ChatGPT.exe'"))
            using (var results = query.Get())
                foreach (ManagementObject row in results) parents[Convert.ToInt32(row["ProcessId"])] = Convert.ToInt32(row["ParentProcessId"]);
            return ids.Where(id => !parents.ContainsKey(id) || !ids.Contains(parents[id])).ToList();
        }
        public bool Running() { return Roots().Count > 0; }
        static bool Exited(Process process)
        {
            try { return process.HasExited; }
            catch (InvalidOperationException) { return true; }
            catch (System.ComponentModel.Win32Exception)
            {
                try { using (var probe = Process.GetProcessById(process.Id)) return probe.HasExited; }
                catch (ArgumentException) { return true; }
            }
        }
        static void Terminate(Process process)
        {
            if (Exited(process)) return;
            try { process.Kill(); }
            catch (InvalidOperationException) { if (!Exited(process)) throw; }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (Exited(process) || process.WaitForExit(1000)) return;
                throw new InvalidOperationException(Language.Text("Windows не смогла закрыть Codex (код ") + ex.NativeErrorCode + Language.Text("). Текущий вход не изменён. Закройте Codex вручную и повторите переключение."), ex);
            }
            if (!process.WaitForExit(5000)) throw new InvalidOperationException(Language.Text("Codex не завершился вовремя. Текущий вход не изменён."));
        }
        public async Task Stop()
        {
            await Task.Run(() =>
            {
                Log("stop_snapshot");
                var roots = Roots();
                var servers = new List<Process>();
                var windows = new List<Process>();
                foreach (var process in Process.GetProcessesByName("ChatGPT"))
                {
                    bool keep = false;
                    try
                    {
                        if (!Exited(process) && String.Equals(ProcessPath(process), Exe, StringComparison.OrdinalIgnoreCase))
                        { var handle = process.Handle; windows.Add(process); keep = true; }
                    }
                    catch (System.ComponentModel.Win32Exception ex) { if (!Exited(process)) throw new InvalidOperationException(Language.Text("Windows не разрешила проверить окно Codex (код ") + ex.NativeErrorCode + ").", ex); }
                    catch (InvalidOperationException) { if (!Exited(process)) throw; }
                    finally { if (!keep) process.Dispose(); }
                }
                using (var query = new ManagementObjectSearcher("SELECT ProcessId, ParentProcessId FROM Win32_Process WHERE Name = 'codex.exe'"))
                using (var rows = query.Get())
                    foreach (ManagementObject row in rows)
                        if (roots.Contains(Convert.ToInt32(row["ParentProcessId"])))
                            try
                            {
                                var p = Process.GetProcessById(Convert.ToInt32(row["ProcessId"]));
                                bool keep = false;
                                try { if (!Exited(p) && String.Equals(ProcessPath(p), Cli, StringComparison.OrdinalIgnoreCase)) { var handle = p.Handle; servers.Add(p); keep = true; } }
                                catch (System.ComponentModel.Win32Exception) { if (!Exited(p)) throw; }
                                finally { if (!keep) p.Dispose(); }
                            }
                            catch (ArgumentException) { }
                try
                {
                Log("stop_close_windows");
                foreach (var p in windows)
                    if (roots.Contains(p.Id) && !Exited(p))
                        try { p.CloseMainWindow(); }
                        catch (System.ComponentModel.Win32Exception) { if (!Exited(p)) throw; }
                if (roots.Count > 0) Thread.Sleep(1500);
                Log("stop_remaining_windows");
                foreach (var process in windows) Terminate(process);
                var until = DateTime.UtcNow.AddSeconds(8);
                while (Running() && DateTime.UtcNow < until) Thread.Sleep(250);
                if (Running()) throw new InvalidOperationException(Language.Text("Не удалось закрыть все окна Codex."));
                    Log("stop_backend");
                    foreach (var p in servers) Terminate(p);
                    Log("stop_complete");
                }
                finally { foreach (var p in servers.Concat(windows)) p.Dispose(); }
            });
        }
        public async Task Start()
        {
            Log("codex_activation_started");
            if (!Running() && File.Exists(Cli) && String.Equals(Cli, Path.Combine(Path.GetDirectoryName(Exe), "resources", "codex.exe"), StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var launch = LiveSwitch.Desktop(AppId, Cli);
                    if (launch != null)
                    using (var desktop = Process.Start(launch))
                    {
                        for (int i = 0; i < 30 && !desktop.HasExited; i++)
                        {
                            await Task.Delay(100);
                            if (Running() && i >= 4) { Log("live_desktop_started"); return; }
                        }
                    }
                }
                catch (Win32Exception) { Log("live_start_unavailable"); }
            }
            var activation = (IActivationManager)new ActivationManager();
            try
            {
                uint processId;
                int result = activation.ActivateApplication(AppId, "", 0, out processId);
                if (result < 0) System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(result);
            }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(activation); }
            var until = DateTime.UtcNow.AddSeconds(45);
            while (!Running() && DateTime.UtcNow < until) await Task.Delay(500);
            if (!Running()) throw new InvalidOperationException(Language.Text("Windows не запустила Codex. Предыдущий вход восстановлен; откройте Codex обычным способом."));
            Log("codex_activation_detected");
        }
        public Process Login(string folder, Action<string> url)
        {
            var start = Hidden(Cli, "-c cli_auth_credentials_store=\"file\" login");
            start.EnvironmentVariables["CODEX_HOME"] = folder;
            foreach (var key in new[] { "OPENAI_API_KEY", "CODEX_API_KEY", "CODEX_ACCESS_TOKEN", "OPENAI_ACCESS_TOKEN", "OPENAI_IDENTITY_TOKEN_FILE", "OPENAI_IDENTITY_PROVIDER_ID" }) start.EnvironmentVariables.Remove(key);
            var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            DataReceivedEventHandler output = (s, e) =>
            {
                if (String.IsNullOrWhiteSpace(e.Data)) return;
                var match = System.Text.RegularExpressions.Regex.Match(e.Data, @"https://auth\.openai\.com/[^\s\x1b]+");
                if (match.Success) url(match.Value.TrimEnd(')', '.', '"'));
            };
            process.OutputDataReceived += output;
            process.ErrorDataReceived += output;
            process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
            return process;
        }
    }
}
