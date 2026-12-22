// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace CodexSwitch
{
    public sealed class Preferences
    {
        public string AccountView { get; set; }
        public bool ShareUsage { get; set; }
        public bool ResetNews { get; set; }
        public string HiddenReset { get; set; }
        public string SentReset { get; set; }
        public bool AutoSwitch { get; set; }
        public bool AutoWarned { get; set; }
        public string ActivityCurrency {get;set;}
        public int ActivityTour { get; set; }
        public bool HiddenStartup { get; set; }
        public bool Notifications { get; set; }
        public bool FiveHour { get; set; }
        public bool Weekly { get; set; }
        public bool Subscription { get; set; }
        static string PathName { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexSwitch", "preferences.json"); } }
        readonly string storage;
        readonly string runKey;
        public Preferences() : this(PathName, RunKey) { }
        public Preferences(string storage, string runKey) { this.storage = storage; this.runKey = runKey; ResetNews = Notifications = FiveHour = Weekly = Subscription = true; }
        public static Preferences Load()
        {
            try { return Identity.Json.Deserialize<Preferences>(LocalFiles.ReadText(PathName)) ?? new Preferences(); }
            catch (IOException) { return new Preferences(); }
            catch (UnauthorizedAccessException) { return new Preferences(); }
            catch (ArgumentException) { return new Preferences(); }
        }
        public void Save() { Vault.AtomicWrite(storage, System.Text.Encoding.UTF8.GetBytes(Identity.Json.Serialize(this))); }
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public bool Autostart
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(runKey)) return key != null && key.GetValue("CodexSwitch") != null; }
        }
        public void SetAutostart(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(runKey))
            {
                if (enabled) key.SetValue("CodexSwitch", "\"" + Assembly.GetExecutingAssembly().Location + "\" --autostart", RegistryValueKind.String);
                else key.DeleteValue("CodexSwitch", false);
            }
        }
        public bool Allows(Notice notice)
        {
            if (!Notifications) return false;
            var id = notice.Id ?? "";
            if (id.Contains(":limit:18000:")) return FiveHour;
            if (id.Contains(":limit:604800:")) return Weekly;
            if (id.Contains(":subscription:")) return Subscription;
            return true;
        }
    }
}
