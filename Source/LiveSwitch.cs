// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
//
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace CodexSwitch
{
    // One instance per Desktop stdio session. No listening TCP port or global CLI override.
    public sealed class LiveSwitch
    {
        const string Marker = "CODEX_SWITCH_BUNDLED_CLI";
        static readonly string Self = typeof(LiveSwitch).Assembly.Location;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        static string Channel(string path)
        {
            return "CodexSwitch.v1." + Identity.AccountKey(WindowsIdentity.GetCurrent().User.Value,
                Path.GetFullPath(path).ToUpperInvariant());
        }

        // Starting ChatGPT.exe directly bypasses Store identity and opens a different Roaming profile.
        internal static string DesktopAlias(string appId)
        {
            if (String.IsNullOrEmpty(appId) || !appId.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase)
                || !appId.EndsWith("!App", StringComparison.OrdinalIgnoreCase)
                || appId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "WindowsApps", appId.Substring(0, appId.Length - 4), "chatgpt-desktop.exe");
        }
        public static ProcessStartInfo Desktop(string appId, string cli)
        {
            var alias = DesktopAlias(appId);
            if (!File.Exists(alias)) return null;
            var start = new ProcessStartInfo(alias) { UseShellExecute = false, WorkingDirectory = Directory.GetParent(Path.GetDirectoryName(cli)).FullName };
            start.EnvironmentVariables["CODEX_CLI_PATH"] = Self;
            start.EnvironmentVariables[Marker] = cli;
            start.EnvironmentVariables.Remove("CODEX_ELECTRON_USER_DATA_PATH");
            start.EnvironmentVariables["CODEX_SWITCH_STORE_APP"] = appId;
            return start;
        }

        // IPC only requests a reload of this profile's existing auth file. No credentials in IPC.
        [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int pid);
        static NamedPipeClientStream Connect(string path)
        {
            var pipe = new NamedPipeClientStream(".", Channel(path), PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            try
            {
                pipe.Connect(80);
                int pid;
                if (GetNamedPipeServerProcessId(pipe.SafePipeHandle, out pid))
                    using (var server = Process.GetProcessById(pid))
                    {
                        var image = Installation.ProcessPath(server);
                        if (String.Equals(image, Self, StringComparison.OrdinalIgnoreCase)) return pipe;
                        // File.Replace moves the running bridge image to backups. Check its original launch path too.
                        var backups = Path.Combine(Path.GetDirectoryName(Self), "backups") + Path.DirectorySeparatorChar;
                        if (!String.IsNullOrEmpty(image) && image.StartsWith(backups, StringComparison.OrdinalIgnoreCase)
                            && String.Equals(server.MainModule.FileName, Self, StringComparison.OrdinalIgnoreCase)) return pipe;
                    }
            }
            catch (Exception) { }
            pipe.Dispose();
            return null;
        }
        public static bool Available(string path) { using (var pipe = Connect(path)) return pipe != null; }
        static bool Reload(NamedPipeClientStream pipe)
        {
            pipe.WriteByte(1);
            var b = new byte[1];
            var read = pipe.ReadAsync(b, 0, 1);
            return read.Wait(26000) && read.Result == 1 && b[0] == 1;
        }
        public static async Task<bool> Apply(Vault vault, byte[] target, bool restore)
        {
            using (var pipe = await Task.Run(() => Connect(vault.AuthPath)))
            {
                if (pipe == null) return false;
                var before = LocalFiles.ReadBytes(vault.AuthPath);
                try
                {
                    var id = Identity.Read(target).Id;
                    vault.Save(before, null);
                    if (!restore) vault.Backup(before);
                    Vault.AtomicWrite(vault.AuthPath, target);
                    try
                    {
                        if (await Task.Run(() => Reload(pipe)) && vault.CurrentId() == id)
                        {
                            vault.Checkpoint("live_account_verified");
                            return true;
                        }
                    }
                    catch (Exception) { }
                    if (vault.CurrentId() == id) Vault.AtomicWrite(vault.AuthPath, before);
                    bool rolledBack = false;
                    try { using (var retry = Connect(vault.AuthPath)) rolledBack = retry != null && await Task.Run(() => Reload(retry)) && vault.CurrentId() == Identity.Read(before).Id; }
                    catch (Exception) { }
                    vault.Checkpoint(rolledBack ? "live_rolled_back" : "live_rollback_unconfirmed");
                    throw new InvalidOperationException(Language.Text(rolledBack ? "Переключение отменено. Предыдущий вход восстановлен." : "Не удалось подтвердить вход. Перезапусти Codex перед продолжением."));
                }
                finally { Array.Clear(before, 0, before.Length); }
            }
        }

        public static bool Handle(string[] args)
        {
            string cli = Environment.GetEnvironmentVariable(Marker);
            if (String.IsNullOrEmpty(cli) || args.Length == 0 || args[0] == "--exit" || args[0] == "--standalone" || args[0] == "--autostart") return false;
            try
            {
                var app = Directory.GetParent(Path.GetDirectoryName(cli)).FullName;
                if (!String.Equals(cli, Path.Combine(app, "resources", "codex.exe"), StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(Path.Combine(app, "ChatGPT.exe"))) throw new InvalidOperationException();
                string home = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (String.IsNullOrWhiteSpace(home)) home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
                var start = new ProcessStartInfo(cli, String.Join(" ", args.Select(Quote))) {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                    RedirectStandardOutput = true, StandardOutputEncoding = Utf8
                };
                start.EnvironmentVariables.Remove(Marker);
                start.EnvironmentVariables["CODEX_CLI_PATH"] = cli;
                start.EnvironmentVariables["CODEX_APP_RUNTIME_CLI_PATH"] = cli;
                if (!args.Contains("app-server") || args.Contains("--help") || args.Contains("daemon") || args.Contains("proxy"))
                {
                    using (var tool = Process.Start(start))
                    {
                        Task.Run(async () => {
                            try { await Console.OpenStandardInput().CopyToAsync(tool.StandardInput.BaseStream); }
                            catch (IOException) { }
                            finally { try { tool.StandardInput.Close(); } catch { } }
                        });
                        tool.StandardOutput.BaseStream.CopyTo(Console.OpenStandardOutput());
                        tool.WaitForExit();
                        Environment.ExitCode = tool.ExitCode;
                    }
                    return true;
                }
                using (var child = Process.Start(start))
                    new LiveSwitch(child, Path.Combine(home, "auth.json"), cli).Run();
            }
            catch { Environment.ExitCode = 1; }
            return true;
        }
        static string Quote(string arg)
        {
            var s = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { slashes++; continue; }
                s.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
                slashes = 0;
            }
            return s.Append('\\', slashes * 2).Append('"').ToString();
        }

        readonly Process child;
        readonly string file, cli;
        readonly StreamWriter input;
        readonly object gate = new object();
        readonly string prefix = "switch-" + Guid.NewGuid().ToString("N");
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 4194304 };
        volatile TaskCompletionSource<Dictionary<string, object>> pending;
        volatile string pendingId;
        volatile string externalId;
        LiveSwitch(Process child, string file, string cli)
        {
            this.child = child; this.file = file; this.cli = cli;
            input = new StreamWriter(child.StandardInput.BaseStream, Utf8) { AutoFlush = true };
        }
        void Send(string line) { lock (input) input.WriteLine(line); }
        Dictionary<string, object> Call(string method, object parameters)
        {
            var id = prefix + Guid.NewGuid().ToString("N");
            var waiter = new TaskCompletionSource<Dictionary<string, object>>();
            pending = waiter; pendingId = id;
            try
            {
                Send(json.Serialize(new { id = id, method = method, @params = parameters }));
                if (!waiter.Task.Wait(8000)) throw new TimeoutException();
                return Identity.Map(waiter.Task.Result["result"]);
            }
            finally { pendingId = null; pending = null; }
        }
        static Dictionary<string, object> Tokens(byte[] bytes)
        {
            return Identity.Map(Identity.Map(Identity.Json.DeserializeObject(Utf8.GetString(bytes).TrimStart('\uFEFF')))["tokens"]);
        }
        bool Login()
        {
            lock (gate)
            {
                var bytes = LocalFiles.ReadBytes(file);
                try
                {
                    var who = Identity.Read(bytes);
                    var tokens = Tokens(bytes);
                    string access = Identity.Text(tokens,"access_token");
                    var login = Call("account/login/start", new { type = "chatgptAuthTokens", accessToken = access,
                        chatgptAccountId = Identity.Text(tokens,"account_id"), chatgptPlanType = who.Plan });
                    if (Identity.Text(login,"type") != "chatgptAuthTokens") return false;
                    externalId = who.Id;
                    var state = Call("getAuthStatus", new { includeToken = true, refreshToken = false });
                    var account = Identity.Map(Call("account/read", new { refreshToken = false })["account"]);
                    return Identity.Text(state,"authToken") == access && Identity.Text(account,"type") == "chatgpt"
                        && !String.IsNullOrEmpty(who.Email) && String.Equals(Identity.Text(account,"email"), who.Email, StringComparison.OrdinalIgnoreCase);
                }
                finally { Array.Clear(bytes, 0, bytes.Length); }
            }
        }
        void Refresh(Dictionary<string,object> request)
        {
            lock (gate)
            {
                try
                {
                    var prior = Identity.Text(Identity.Map(request["params"]), "previousAccountId");
                    byte[] bytes = LocalFiles.ReadBytes(file), updated = null;
                    try
                    {
                        string accountId = Identity.Text(Tokens(bytes),"account_id");
                        if (Identity.Read(bytes).Id != externalId || (!String.IsNullOrEmpty(prior) && accountId != prior)) throw new InvalidOperationException();
                        updated = new OfficialAuthVerifier(cli, Path.GetDirectoryName(file)).Verify(bytes).GetAwaiter().GetResult();
                        var check = LocalFiles.ReadBytes(file);
                        try { if (!bytes.SequenceEqual(check)) throw new InvalidOperationException(); }
                        finally { Array.Clear(check,0,check.Length); }
                        Vault.AtomicWrite(file, updated);
                        var t = Tokens(updated);
                        Send(json.Serialize(new { id = request["id"], result = new { accessToken = Identity.Text(t,"access_token"),
                            chatgptAccountId = accountId, chatgptPlanType = Identity.Read(updated).Plan } }));
                    }
                    finally { Array.Clear(bytes,0,bytes.Length); if (updated != null) Array.Clear(updated,0,updated.Length); }
                }
                catch { Send(json.Serialize(new { id = request["id"], error = new { code = -32000, message = "Sign in again" } })); }
            }
        }
        void Listen()
        {
            var security = new PipeSecurity();
            security.SetAccessRuleProtection(true,false);
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            while (!child.HasExited)
            {
                using (var pipe = new NamedPipeServerStream(Channel(file), PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous, 128, 128, security))
                {
                    try
                    {
                        pipe.WaitForConnection();
                        var b = new byte[1];
                        var read = pipe.ReadAsync(b,0,1);
                        if (!read.Wait(2000) || read.Result != 1 || b[0] != 1) continue;
                        bool ok = false;
                        var view = View.Capture(cli);
                        string thread = lastThread;
                        try { ok = Login(); } catch { }
                        if (ok && view != null) Task.Run(() => view.Restore(thread));
                        pipe.WriteByte(ok ? (byte)1 : (byte)0);
                    }
                    catch (IOException) { }
                    catch (AggregateException) { }
                }
            }
        }
        // Desktop can recreate its BrowserWindow on account/updated while keeping the same server.
        sealed class View
        {
            [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
            delegate bool Callback(IntPtr window, IntPtr param);
            [DllImport("user32.dll")] static extern bool EnumWindows(Callback callback, IntPtr param);
            [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
            [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
            [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
            [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int show);
            [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
            [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, int flags);
            [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
            readonly int pid;
            readonly string exe;
            IntPtr previous;
            Rect bounds;
            bool maximized, minimized;
            IntPtr Main()
            {
                IntPtr best = IntPtr.Zero;
                long size = 0;
                EnumWindows((h, unused) => {
                    int owner; Rect r;
                    GetWindowThreadProcessId(h, out owner);
                    if (owner == pid && IsWindowVisible(h) && GetWindowRect(h, out r))
                    {
                        long area = (long)(r.Right-r.Left)*(r.Bottom-r.Top);
                        if (area > size) { size = area; best = h; }
                    }
                    return true;
                }, IntPtr.Zero);
                return best;
            }
            View(int pid, string exe) { this.pid = pid; this.exe = exe; }
            public static View Capture(string cli)
            {
                try
                {
                    string exe = Path.Combine(Directory.GetParent(Path.GetDirectoryName(cli)).FullName, "ChatGPT.exe");
                    int id = Process.GetCurrentProcess().Id;
                    View view = null;
                    for (int n=0; n<5; n++)
                    {
                        using (var proc = new System.Management.ManagementObject("Win32_Process.Handle='" + id + "'"))
                            id = Convert.ToInt32(proc["ParentProcessId"]);
                        using (var parent = Process.GetProcessById(id))
                        {
                            if (!String.Equals(parent.ProcessName,"ChatGPT",StringComparison.OrdinalIgnoreCase) ||
                                !String.Equals(Installation.ProcessPath(parent),exe,StringComparison.OrdinalIgnoreCase)) break;
                            view = new View(id,exe);
                        }
                    }
                    if (view == null) return null;
                    var old = SetThreadDpiAwarenessContext(new IntPtr(-4));
                    try
                    {
                        view.previous = view.Main();
                        if (!GetWindowRect(view.previous,out view.bounds)) return null;
                        view.maximized = IsZoomed(view.previous);
                        view.minimized = IsIconic(view.previous);
                        return view;
                    }
                    finally { SetThreadDpiAwarenessContext(old); }
                }
                catch { return null; }
            }
            public void Restore(string thread)
            {
                try
                {
                    IntPtr current = IntPtr.Zero;
                    for (int n=0; n<60; n++)
                    {
                        Thread.Sleep(100);
                        current = Main();
                        if (current != IntPtr.Zero && current != previous) break;
                    }
                    if (current == IntPtr.Zero || current == previous) return;
                    var old = SetThreadDpiAwarenessContext(new IntPtr(-4));
                    try
                    {
                        if (minimized) ShowWindowAsync(current, 7);
                        else if (maximized) ShowWindowAsync(current, 3);
                        else SetWindowPos(current,IntPtr.Zero,bounds.Left,bounds.Top,bounds.Right-bounds.Left,bounds.Bottom-bounds.Top,0x14);
                    }
                    finally { SetThreadDpiAwarenessContext(old); }
                    if (thread == null || minimized) return;
                    Thread.Sleep(2200);
                    if (Main() != current) return;
                    var alias = DesktopAlias(Environment.GetEnvironmentVariable("CODEX_SWITCH_STORE_APP"));
                    if (!File.Exists(alias)) return;
                    var open = new ProcessStartInfo(alias, "codex://threads/" + thread) { UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe) };
                    open.EnvironmentVariables.Remove("CODEX_ELECTRON_USER_DATA_PATH");
                    using (var activation = Process.Start(open)) { }
                }
                catch { }
            }
        }
        volatile string lastThread;
        void Observe(string line)
        {
            if (line.Length > 1048576 || !(line.Contains("\"thread/turns/list\"") || line.Contains("\"thread/resume\"") || line.Contains("\"turn/start\"") || line.Contains("\"thread/read\""))) return;
            try
            {
                var request = Identity.Map(Identity.Json.DeserializeObject(line));
                var args = Identity.Map(request["params"]);
                string method = Identity.Text(request,"method");
                if (method == "thread/read" && (!args.ContainsKey("includeTurns") || !true.Equals(args["includeTurns"]))) return;
                if (method != "thread/turns/list" && method != "thread/resume" && method != "turn/start" && method != "thread/read") return;
                Guid id;
                if (Guid.TryParseExact(Identity.Text(args,"threadId"), "D", out id)) lastThread = id.ToString("D");
            }
            catch { }
        }

        void Run()
        {
            var output = new StreamWriter(Console.OpenStandardOutput(), Utf8) { AutoFlush = true };
            Task.Run(() => {
                try
                {
                    var reader = new StreamReader(Console.OpenStandardInput(), Utf8);
                    string request;
                    while ((request = reader.ReadLine()) != null) { Observe(request); Send(request); }
                }
                catch (IOException) { }
                finally { lock(input) input.Close(); }
            });
            Task.Run((Action)Listen);
            try
            {
                var parser = new JavaScriptSerializer { MaxJsonLength = 4194304 };
                string line;
                while ((line = child.StandardOutput.ReadLine()) != null)
                {
                    if (line.Length <= 4194304 && (line.Contains(prefix) || line.Contains("account/chatgptAuthTokens/refresh")))
                    {
                        var response = Identity.Map(parser.DeserializeObject(line));
                        var id = Identity.Text(response,"id");
                        if (id.StartsWith(prefix,StringComparison.Ordinal))
                        {
                            var waiter = pending;
                            if (waiter != null && pendingId == id) waiter.TrySetResult(response);
                            continue;
                        }
                        if (externalId != null && Identity.Text(response,"method") == "account/chatgptAuthTokens/refresh")
                        {
                            Task.Run(() => Refresh(response));
                            continue;
                        }
                    }
                    output.WriteLine(line);
                }
            }
            finally { if (!child.WaitForExit(2000)) child.Kill(); }
        }
    }
}
