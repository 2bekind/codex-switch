// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace CodexSwitch
{
    public sealed class WindowsNotifications
    {
        public const string AppId = "CodexSwitch.Desktop";
        object notifier;
        Type manager;
        Type toastType;
        static string shellIcon;
        static string IconFile()
        {
            if (shellIcon != null) return shellIcon;
            byte[] bytes;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon.ico"))
            using (var buffer = new MemoryStream()) { stream.CopyTo(buffer); bytes = buffer.ToArray(); }
            string digest;
            using (var sha = SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").Substring(0, 12);
            shellIcon = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexSwitch", "app-" + digest + ".ico");
            if (!File.Exists(shellIcon)) Vault.AtomicWrite(shellIcon, bytes);
            return shellIcon;
        }
        static void Put(IPropertyStore store, uint id, string text)
        {
            var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = id };
            var value = new PropVariant { Type = 31, Pointer = Marshal.StringToCoTaskMemUni(text) };
            try { store.SetValue(ref key, ref value); } finally { PropVariantClear(ref value); }
        }
        public static void ConfigureProcess() { Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID(AppId)); }
        public static void ConfigureWindow(IntPtr handle)
        {
            IPropertyStore store;
            var iid = typeof(IPropertyStore).GUID;
            Marshal.ThrowExceptionForHR(SHGetPropertyStoreForWindow(handle, ref iid, out store));
            try
            {
                Put(store, 2, "\"" + Assembly.GetExecutingAssembly().Location + "\"");
                Put(store, 3, IconFile() + ",0");
                Put(store, 4, "Codex Switch");
                Put(store, 5, AppId);
                store.Commit();
            }
            finally { Marshal.FinalReleaseComObject(store); }
        }
        public string Setting
        {
            get
            {
                if (notifier == null) return "NotRegistered";
                try { return notifier.GetType().GetProperty("Setting").GetValue(notifier, null).ToString(); }
                catch (TargetInvocationException ex) { if (ex.InnerException != null && ex.InnerException.HResult == unchecked((int)0x80070490)) return "Unknown"; throw; }
            }
        }
        public static string Xml(Notice notice)
        {
            return "<toast><visual><binding template=\"ToastGeneric\"><text>" + SecurityElement.Escape(notice.Title ?? "Codex Switch") + "</text><text>" + SecurityElement.Escape(notice.Body ?? "") + "</text></binding></visual></toast>";
        }
        static string Tag(Notice notice)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(notice.Id))).Replace("-", "").Substring(0, 16);
        }
        public void Register()
        {
            if (notifier != null) return;
            string exe = Assembly.GetExecutingAssembly().Location;
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexSwitch");
            Directory.CreateDirectory(root);
            byte[] imageBytes;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon.png"))
            using (var buffer = new MemoryStream()) { stream.CopyTo(buffer); imageBytes = buffer.ToArray(); }
            string digest;
            using (var sha = SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(imageBytes)).Replace("-", "").Substring(0, 12);
            string image = Path.Combine(root, "notification-" + digest + ".png");
            if (!File.Exists(image)) Vault.AtomicWrite(image, imageBytes);
            using (var registration = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + AppId))
            {
                registration.SetValue("DisplayName", "Codex Switch");
                registration.SetValue("IconUri", image);
                registration.SetValue("ShowInSettings", 1, RegistryValueKind.DWord);
            }
            var link = (IShellLink)new ShellLink();
            try
            {
                link.SetPath(exe); link.SetArguments(""); link.SetDescription("Codex Switch"); link.SetWorkingDirectory(Path.GetDirectoryName(exe)); link.SetIconLocation(IconFile(), 0); link.SetShowCmd(1);
                var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
                var value = new PropVariant { Type = 31, Pointer = Marshal.StringToCoTaskMemUni(AppId) };
                try { var store = (IPropertyStore)link; store.SetValue(ref key, ref value); store.Commit(); }
                finally { PropVariantClear(ref value); }
                string shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Codex Switch.lnk");
                ((IPersistFile)link).Save(shortcut, true);
                SHChangeNotify(0x2000, 0x5, shortcut, IntPtr.Zero);
                SHChangeNotify(0x2000, 0x5, exe, IntPtr.Zero);
                SHChangeNotify(0x1000, 0x5, Path.GetDirectoryName(exe), IntPtr.Zero);
            }
            finally { Marshal.FinalReleaseComObject(link); }
            Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID(AppId));
            manager = Type.GetType("Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType=WindowsRuntime", true);
            toastType = Type.GetType("Windows.UI.Notifications.ToastNotification, Windows.UI.Notifications, ContentType=WindowsRuntime", true);
            notifier = manager.GetMethod("CreateToastNotifier", new[] { typeof(string) }).Invoke(null, new object[] { AppId });
        }
        public bool Show(Notice notice, DateTimeOffset? expires = null)
        {
            Register();
            string setting = Setting;
            if (setting != "Enabled" && setting != "Unknown") return false;
            var xmlType = Type.GetType("Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom, ContentType=WindowsRuntime", true);
            var xml = Activator.CreateInstance(xmlType);
            xmlType.GetMethod("LoadXml", new[] { typeof(string) }).Invoke(xml, new object[] { Xml(notice) });
            var toast = Activator.CreateInstance(toastType, new object[] { xml });
            toastType.GetProperty("Tag").SetValue(toast, Tag(notice), null);
            toastType.GetProperty("Group").SetValue(toast, "accounts", null);
            toastType.GetProperty("ExpirationTime").SetValue(toast, expires ?? DateTimeOffset.UtcNow.AddDays(1), null);
            notifier.GetType().GetMethod("Show").Invoke(notifier, new object[] { toast });
            return true;
        }
        public bool InHistory(Notice notice)
        {
            Register();
            var history = manager.GetProperty("History").GetValue(null, null);
            var entries = (IEnumerable)history.GetType().GetMethod("GetHistory", new[] { typeof(string) }).Invoke(history, new object[] { AppId });
            foreach (var entry in entries) if ((string)toastType.GetProperty("Tag").GetValue(entry, null) == Tag(notice)) return true;
            return false;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr window, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern void SHChangeNotify(uint eventId, uint flags, [MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr secondPath);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant value);
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
        [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Format; public uint Id; }
        [StructLayout(LayoutKind.Explicit, Size = 24)] struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public IntPtr Pointer; }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount(out uint count);
            void GetAt(uint index, out PropertyKey key);
            void GetValue(ref PropertyKey key, out PropVariant value);
            void SetValue(ref PropertyKey key, ref PropVariant value);
            void Commit();
        }
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLink
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int command);
            void SetShowCmd(int command);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
    }
}
