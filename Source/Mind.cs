// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CodexSwitch
{
    static class MindRuntime
    {
        internal static readonly string Root =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Codex Switch", "Mind");
        internal static byte[] Resource(string name)
        {
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) using (
                var buffer = new MemoryStream())
            {
                input.CopyTo(buffer);
                return buffer.ToArray();
            }
        }
        static int registered;
        internal static void Register()
        {
            if (Interlocked.Exchange(ref registered, 1) == 0)
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }
        static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            return name == "Microsoft.Web.WebView2.Core" || name == "Microsoft.Web.WebView2.Wpf"
                       ? Assembly.Load(Resource(name + ".dll"))
                       : null;
        }
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibrary(string path);
        static bool ready;
        internal static void Init()
        {
            if (ready)
                return;
            string folder = Path.Combine(Root, "1.0.3537.50", Environment.Is64BitProcess ? "x64" : "x86");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "WebView2Loader.dll");
            var bytes = Resource("WebView2Loader.dll");
            if (!File.Exists(file) || !bytes.SequenceEqual(File.ReadAllBytes(file)))
                File.WriteAllBytes(file, bytes);
            string z = Path.Combine(folder, "libzstd.dll");
            bytes = Resource("libzstd.dll");
            if (!File.Exists(z) || !bytes.SequenceEqual(File.ReadAllBytes(z)))
                File.WriteAllBytes(z, bytes);
            if (LoadLibrary(z) == IntPtr.Zero)
                throw new IOException("Zstandard");
            CoreWebView2Environment.SetLoaderDllFolderPath(folder);
            ready = true;
        }
    }

    sealed class MindReader : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Chunk
        {
            public IntPtr ptr;
            public UIntPtr size, pos;
        }
        [DllImport("libzstd.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr ZSTD_createDStream();
        [DllImport("libzstd.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern UIntPtr ZSTD_initDStream(IntPtr ctx);
        [DllImport("libzstd.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern UIntPtr ZSTD_decompressStream(IntPtr ctx, ref Chunk output, ref Chunk input);
        [DllImport("libzstd.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern uint ZSTD_isError(UIntPtr value);
        [DllImport("libzstd.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern UIntPtr ZSTD_freeDStream(IntPtr ctx);
        readonly FileStream stream;
        readonly byte[] input = new byte[131072];
        IntPtr ctx;
        Chunk src;
        GCHandle pin;
        bool drained = true, complete;
        public long Position { get; private set; }
        public MindReader(string path, long offset)
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 131072);
            if (!path.EndsWith(".zst"))
            {
                stream.Position = Position = offset;
                return;
            }
            ctx = ZSTD_createDStream();
            if (ctx == IntPtr.Zero || ZSTD_isError(ZSTD_initDStream(ctx)) != 0)
            {
                Dispose();
                throw new IOException();
            }
            pin = GCHandle.Alloc(input, GCHandleType.Pinned);
            src.ptr = pin.AddrOfPinnedObject();
        }
        public int Read(byte[] data)
        {
            if (ctx == IntPtr.Zero)
            {
                int n = stream.Read(data, 0, data.Length);
                Position += n;
                return n;
            }
            var output = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                var dst = new Chunk { ptr = output.AddrOfPinnedObject(), size = (UIntPtr)data.Length };
                while (dst.pos == UIntPtr.Zero)
                {
                    if (drained && src.pos == src.size)
                    {
                        int n = stream.Read(input, 0, input.Length);
                        if (n == 0)
                        {
                            if (!complete)
                                throw new IOException();
                            return 0;
                        }
                        src.pos = UIntPtr.Zero;
                        src.size = (UIntPtr)n;
                    }
                    var result = ZSTD_decompressStream(ctx, ref dst, ref src);
                    if (ZSTD_isError(result) != 0)
                        throw new IOException();
                    complete = result == UIntPtr.Zero;
                    drained = complete || dst.pos != dst.size;
                }
                int read = (int)dst.pos.ToUInt32();
                Position += read;
                return read;
            }
            finally
            {
                output.Free();
            }
        }
        public void Dispose()
        {
            if (ctx != IntPtr.Zero)
                ZSTD_freeDStream(ctx);
            if (pin.IsAllocated)
                pin.Free();
            stream.Dispose();
        }
    }

    sealed class MindIndex
    {
        readonly string home = Environment.GetEnvironmentVariable("CODEX_HOME") ??
                               Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
        readonly Dictionary<string, string> stamps = new Dictionary<string, string>();
        readonly string folder;
        public MindIndex()
        {
            folder = Path.Combine(MindRuntime.Root, Identity.AccountKey(home, "mind3"));
            Directory.CreateDirectory(folder);
        }
        public string Read(string name)
        {
            string path = Path.Combine(folder, name);
            return File.Exists(path) ? File.ReadAllText(path) : "{}";
        }
        public void Write(string name, string value)
        {
            var path = Path.Combine(folder, name);
            var tmp = path + "." + Guid.NewGuid().ToString("N");
            File.WriteAllText(tmp, value, new UTF8Encoding(false));
            if (File.Exists(path))
                File.Replace(tmp, path, null);
            else
                File.Move(tmp, path);
        }
        static readonly Regex privateData =
            new Regex(@"(?i)(?:api[_ -]?key|secret|password|passwd|парол|токен|token|authorization|cookie|bearer|private " +
                      @"key|ключ|access[_ " +
                      @"-]?key|credentials?|(?:sk|ghp|github_pat|xox[baprs])[-_]|[a-z0-9_+/=-]{32,}|://" +
                      @"\S+[:?@]\S+|[\w.+-]{1,64}@[\w.-]+\.\w+)",
                      RegexOptions.Compiled);
        static string Clean(string text)
        {
            if (String.IsNullOrWhiteSpace(text))
                return "";
            text = Regex.Replace(text, @"(?is)-----BEGIN[^-]*PRIVATE KEY-----.*?(?:-----END[^-]*PRIVATE KEY-----|$)", "…");
            return String.Join("\n", text.Split('\n').Select(line => privateData.IsMatch(line) ? "…" : line)).Trim();
        }
        public class Row
        {
            public string text, date, kind, project, chat, identity;
            public int n;
        }
        public class Cache
        {
            public string stamp { get; set; }
            public string project { get; set; }
            public string owner { get; set; }
            public string chat { get; set; }
            public long offset;
            public List<Row> rows = new List<Row>();
        }
        class Message
        {
            public string timestamp { get; set; }
            public string type { get; set; }
            public Body payload { get; set; }
        }
        class Body
        {
            public string type { get; set; }
            public string role { get; set; }
            public string cwd { get; set; }
            public string id { get; set; }
            public string creator_account_id { get; set; }
            public string creator_user_id { get; set; }
            public Part[] content { get; set; }
        }
        class Part
        {
            public string text { get; set; }
            public string type { get; set; }
        }
        Cache Load(FileInfo file, int source, string key, string stamp, CancellationToken cancel)
        {
            Cache cache = null;
            try
            {
                cache = json.Deserialize<Cache>(Read(key));
            }
            catch
            {
            }
            if (cache != null && cache.stamp == stamp)
                return cache;
            if (source == 2)
            {
                cache = new Cache { project = "Codex", owner = "?", chat = "" };
                string project = "", group = "";
                var seen = new HashSet<string>();
                foreach (string part in Regex.Split(File.ReadAllText(file.FullName), @"(?m)(?=^#{1,2} )"))
                {
                    if (part.StartsWith("# Task Group:"))
                    {
                        group = Clean(part.Split('\n') [0].Substring(13));
                        project = "";
                    }
                    string cwd = Regex.Match(part, @"cwd=(.+?)(?:, rollout_path=|, updated_at=|\r?\n)").Groups[1].Value;
                    if (cwd.Length > 0)
                        project = Clean(cwd);
                    string chat = Regex.Match(part, @"thread_id=([0-9a-fA-F-]{36})").Groups[1].Value;
                    Guid id;
                    if (!Guid.TryParse(chat, out id))
                        chat = "";
                    DateTime utc = file.CreationTimeUtc;
                    DateTime parsed;
                    if (DateTime.TryParse(Regex.Match(part, @"updated_at=([0-9T:+.Z-]+)").Groups[1].Value, out parsed))
                        utc = parsed.ToUniversalTime();
                    var value = Clean(Regex.Replace(part,
                                                    @"(?m)^(?:### (?:rollout_summary_files|keywords)|- " +
                                                    @"rollout_summaries/.*|scope:.*|applies_to:.*)\r?$",
                                                    ""))
                                    .TrimStart('#', ' ');
                    value = Regex.Replace(value, @"\n{3,}", "\n\n");
                    if (value.Length < 3 || value.StartsWith("Task Group:"))
                        continue;
                    string identity = Identity.AccountKey(group + chat, value.Split('\n')[0]);
                    if (!seen.Add(identity))
                        identity = Identity.AccountKey(identity, value);
                    cache.rows.Add(new Row { text = value, date = utc.ToString("o"), kind = "memory", n = cache.rows.Count,
                                             project = project, chat = chat, identity = identity });
                }
            }
            else
            {
                if (file.Name.EndsWith(".zst") || cache == null || cache.offset <= 0 || file.Length <= cache.offset ||
                    cache.stamp == null || !cache.stamp.StartsWith("v4-") || !cache.stamp.EndsWith("-" + source))
                    cache = new Cache { owner = "?", project = "", chat = "" };
                using (var stream = new MindReader(file.FullName, cache.offset))
                {
                    var buffer = new byte[65536];
                    using (var line = new MemoryStream())
                    {
                        int count;
                        while ((count = stream.Read(buffer)) > 0)
                        {
                            cancel.ThrowIfCancellationRequested();
                            int start = 0;
                            while (start < count)
                            {
                                int end = Array.IndexOf(buffer, (byte)10, start, count - start);
                                int len = (end < 0 ? count : end) - start;
                                if (line.Length <= 8388608)
                                    line.Write(buffer, start, len);
                                if (end < 0)
                                    break;
                                if (line.Length <= 8388608)
                                    Parse(cache, line);
                                line.SetLength(0);
                                start = end + 1;
                                cache.offset = stream.Position - count + start;
                            }
                        }
                    }
                }
            }
            cache.stamp = stamp;
            Write(key, json.Serialize(cache));
            return cache;
        }
        void Parse(Cache cache, MemoryStream line)
        {
            var header = Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)Math.Min(line.Length, 320));
            if (!header.Contains("\"session_meta\"") &&
                !(header.Contains("\"response_item\"") && header.Contains("\"message\"")))
                return;
            try
            {
                var msg = json.Deserialize<Message>(Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length));
                var p = msg.payload;
                if (p == null)
                    return;
                if (msg.type == "session_meta")
                {
                    cache.project = Clean(p.cwd);
                    Guid id;
                    if (Guid.TryParse(p.id, out id))
                        cache.chat = id.ToString();
                    if (p.creator_account_id != null && p.creator_user_id != null)
                        cache.owner = Identity.AccountKey(p.creator_account_id, p.creator_user_id);
                    return;
                }
                if (msg.type != "response_item" || p.type != "message" || (p.role != "user" && p.role != "assistant") ||
                    p.content == null)
                    return;
                string value =
                    String
                        .Join("\n",
                              p.content.Where(c => c.type == "input_text" || c.type == "output_text").Select(c => c.text))
                        .Trim();
                if (Regex.IsMatch(value, @"^(?:# AGENTS\.md|<environment_context>|<turn_aborted>|<permissions " +
                                         @"instructions>|<subagent_notification>|<INSTRUCTIONS>|<skill>)"))
                    return;
                value = Clean(value);
                if (value.Trim('…', ' ', '\r', '\n').Length > 0)
                    cache.rows.Add(new Row { text = value, date = msg.timestamp, kind = p.role, n = cache.rows.Count });
            }
            catch (ArgumentException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }
        bool first = true;
        public void Scan(int mask, Action<string> send, CancellationToken cancel)
        {
            var files = new Dictionary<string, Tuple<FileInfo, int>>();
            int errors = 0;
            var roots = new[] { "sessions", "archived_sessions", "memories" };
            for (int i = 0; i < 3; i++)
            {
                if ((mask & (1 << i)) != 0)
                    continue;
                var dir = new DirectoryInfo(Path.Combine(home, roots[i]));
                if (!dir.Exists)
                    continue;
                try
                {
                    foreach (var f in dir.EnumerateFiles(i == 2 ? "*.md" : "rollout-*.jsonl*", SearchOption.AllDirectories))
                    {
                        if (i == 2 &&
                            !f.FullName.Contains(Path.DirectorySeparatorChar + "ad_hoc" + Path.DirectorySeparatorChar) &&
                            f.Name != "MEMORY.md")
                            continue;
                        if (i != 2 && !f.Name.EndsWith(".jsonl") && !f.Name.EndsWith(".jsonl.zst"))
                            continue;
                        var key = Identity.AccountKey(f.Name.Replace(".jsonl.zst", ".jsonl"), "source") + ".idx";
                        if (!files.ContainsKey(key) ||
                            (files[key].Item1.Name.EndsWith(".zst") && f.Name.EndsWith(".jsonl")))
                            files[key] = Tuple.Create(f, i);
                    }
                }
                catch (IOException)
                {
                    errors++;
                }
                catch (UnauthorizedAccessException)
                {
                    errors++;
                }
            }
            foreach (string path in Directory.GetFiles(folder, "*.idx"))
                if (!files.ContainsKey(Path.GetFileName(path)))
                    File.Delete(path);
            int done = 0;
            bool changed = first;
            first = false;
            foreach (string k in stamps.Keys.Except(files.Keys).ToArray())
            {
                stamps.Remove(k);
                changed = true;
            }
            foreach (var pair in files)
            {
                cancel.ThrowIfCancellationRequested();
                var f = pair.Value.Item1;
                int source = pair.Value.Item2;
                done++;
                try
                {
                    string stamp = (source == 2 ? "v5-" : "v4-") + f.Length + "-" + f.LastWriteTimeUtc.Ticks + "-" + source;
                    string old;
                    if (stamps.TryGetValue(pair.Key, out old) && old == stamp)
                        continue;
                    var cache = Load(f, source, pair.Key, stamp, cancel);
                    send(json.Serialize(new { key = pair.Key, source, cache, modified = f.LastWriteTimeUtc.ToString("o"),
                                              done, total = files.Count }));
                    stamps[pair.Key] = stamp;
                    changed = true;
                }
                catch (IOException)
                {
                    errors++;
                }
                catch (UnauthorizedAccessException)
                {
                    errors++;
                }
            }
            if (changed || errors > 0)
                send(json.Serialize(new { keys = files.Keys.ToArray(), errors }));
        }
    }

    internal sealed partial class ActivityDrawer
    {
        const double MindTravel = 710 - 328;
        bool mind, mindExpanded;
        WebView2CompositionControl browser;
        CancellationTokenSource life;
        readonly SemaphoreSlim indexLock = new SemaphoreSlim(1);
        static CoreWebView2Environment environment;
        void ResizeMind(bool full, bool animate = true)
        {
            mindExpanded = full;
            SetMindExtent(full ? MindTravel : 0, animate);
            if (mind && browser != null && browser.CoreWebView2 != null)
                browser.CoreWebView2.PostWebMessageAsJson(full ? "{\"expanded\":true}" : "{\"expanded\":false}");
        }
        void SetMindExtent(double extra, bool animate)
        {
            double fraction = Math.Max(0, Math.Min(1, extra / MindTravel));
            SetMindHeight(Get<Grid>("ActivitySheet"), 328 + MindTravel * fraction, animate);
            SetMindHeight(Get<Grid>("MindHost"), 240 + 380 * fraction, animate);
        }
        static void SetMindHeight(Grid element, double target, bool animate)
        {
            double current = element.Height;
            if (element.HasAnimatedProperties)
                element.BeginAnimation(FrameworkElement.HeightProperty, null);
            element.Height = target;
            if (animate && SystemParameters.ClientAreaAnimation && Math.Abs(target - current) > 1)
                element.BeginAnimation(FrameworkElement.HeightProperty, DrawerMotion(current, target, target > current));
        }
        void StopMind()
        {
            if (life != null) { life.Cancel(); life.Dispose(); life = null; }
            Get<Grid>("MindHost").Children.Clear();
            if (browser != null)
            {
                browser.Dispose();
                browser = null;
            }
        }
        void SwitchSection(bool next)
        {
            if (next == mind)
                return;
            mind = next;
            ResizeMind(false, false);
            var host = Get<Grid>("MindHost");
            var body = Get<StackPanel>("ActivityBody");
            body.Visibility = Get<StackPanel>("ActivityYears").Visibility =
                mind ? Visibility.Collapsed : Visibility.Visible;
            host.Visibility = mind ? Visibility.Visible : Visibility.Collapsed;
            Label("ActivityTitle").Text = mind ? "Mind" : L("Активность токенов", "Token activity");
            if (mind)
                StartMind(host);
            else
            {
                StopMind();
                Appear(body);
                Draw();
            }
        }
        async void StartMind(Grid host)
        {
            life = new CancellationTokenSource();
            var token = life.Token;
            host.Children.Clear();
            var status =
                new TextBlock { Text = L("Загрузка…", "Loading…"), HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center };
            host.Children.Add(status);
            try
            {
                MindRuntime.Init();
                var index = new MindIndex();
                var view = browser = new WebView2CompositionControl();
                view.DefaultBackgroundColor = System.Drawing.Color.Transparent;
                host.Children.Add(view);
                if (environment == null)
                    environment = await CoreWebView2Environment.CreateAsync(
                        null, Path.Combine(MindRuntime.Root, "Web"),
                        new CoreWebView2EnvironmentOptions(
                            "--disable-features=AutofillServerCommunication --disable-background-networking"));
                if (token.IsCancellationRequested)
                    return;
                await view.EnsureCoreWebView2Async(environment);
                if (token.IsCancellationRequested)
                    return;
                var core = view.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                view.ZoomFactor = 1;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.IsPinchZoomEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.NewWindowRequested += (s, e) => e.Handled = true;
                bool navigated = false;
                core.NavigationStarting += (s, e) => {
                    e.Cancel = navigated || (e.Uri != "about:blank" && !e.Uri.StartsWith("data:text/html"));
                    navigated = true;
                };
                int mask = -1;
                core.WebMessageReceived += async (s, e) =>
                {
                    if (token.IsCancellationRequested)
                        return;
                    string msg = e.TryGetWebMessageAsString();
                    if (msg.StartsWith("width:"))
                    {
                        int width;
                        if (Int32.TryParse(msg.Substring(6), out width) && width > 0 && Math.Abs(width - 552) > 2)
                            view.ZoomFactor = Math.Max(.25, Math.Min(4, view.ZoomFactor * width / 552.0));
                    }
                    else if (msg == "full" || msg == "small")
                        ResizeMind(msg == "full");
                    else if (msg == "close")
                        Close();
                    else if (msg.StartsWith("save:"))
                    {
                        try
                        {
                            index.Write("changes.json", msg.Substring(5));
                        }
                        catch
                        {
                            core.PostWebMessageAsJson("{\"saveFailed\":true}");
                        }
                    }
                    else if (msg.StartsWith("chat:"))
                    {
                        Guid id;
                        if (Guid.TryParse(msg.Substring(5), out id))
                            try
                            {
                                System.Diagnostics.Process.Start("codex://threads/" + id);
                            }
                            catch
                            {
                                core.PostWebMessageAsJson("{\"chatFailed\":true}");
                            }
                    }
                    else if (msg.StartsWith("scan:"))
                    {
                        int m;
                        if (!Int32.TryParse(msg.Substring(5), out m) || m < 0 || m > 7)
                            return;
                        if (mask != -1)
                        {
                            mask = m;
                            return;
                        }
                        mask = m;
                        try
                        {
                            while (!token.IsCancellationRequested)
                            {
                                int current = mask;
                                await indexLock.WaitAsync(token);
                                try
                                {
                                    Action<string> post = json => window.Dispatcher.Invoke(new Action(() => {
                                        if (!token.IsCancellationRequested)
                                            core.PostWebMessageAsJson(json);
                                    }));
                                    await Task.Run(() => index.Scan(current, post, token), token);
                                }
                                finally
                                {
                                    indexLock.Release();
                                }
                                for (int i = 0; i < 60 && current == mask; i++)
                                    await Task.Delay(250, token);
                            }
                        }
                        catch (OperationCanceledException)
                        {
                        }
                        catch
                        {
                            if (!token.IsCancellationRequested)
                                core.PostWebMessageAsJson("{\"failed\":true}");
                        }
                    }
                };
                core.NavigationCompleted += async (s, e) =>
                {
                    if (token.IsCancellationRequested)
                        return;
                    host.Children.Remove(status);
                    Appear(view);
                    if (window.IsActive && Get<Button>("SectionFilter").IsKeyboardFocusWithin)
                        view.Focus();
                    var json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
                    object edits;
                    try
                    {
                        edits = json.DeserializeObject(index.Read("changes.json"));
                    }
                    catch
                    {
                        edits = new object();
                    }
                    var ru = !Language.English;
                    var light = Theme.IsLight(window);
                    var accounts = Get<ItemsControl>("Accounts")
                                       .Items.OfType<Account>()
                                       .Where(a => !String.IsNullOrEmpty(a.Id))
                                       .GroupBy(a => a.Id)
                                       .ToDictionary(g => g.Key, g => g.First().Label);
                    var payload = await Task.Run(() => json.Serialize(new {
                        init = true, ru, light, edits, accounts,
                        anatomyData = Convert.ToBase64String(MindRuntime.Resource("Mind.bin")),
                        atlasNotice = Encoding.UTF8.GetString(MindRuntime.Resource("MindAtlas.txt"))
                    }));
                    if (!token.IsCancellationRequested)
                    {
                        core.PostWebMessageAsJson(payload);
                        if (mindExpanded) core.PostWebMessageAsJson("{\"expanded\":true}");
                    }
                };
                core.NavigateToString(Encoding.UTF8.GetString(MindRuntime.Resource("Mind.html")));
            }
            catch (Exception error)
            {
                if (token.IsCancellationRequested)
                    return;
                host.Children.Clear();
                status.Text = L("Не удалось открыть Mind · ", "Mind unavailable · ") + error.GetType().Name;
                host.Children.Add(status);
#if DIAGNOSTICS
                System.Diagnostics.Debug.WriteLine(error);
#endif
            }
        }
#if DIAGNOSTICS
        public async Task TestMind(string path)
        {
            try
            {
                SetOpen(true);
                await Task.Delay(500);
                OpenMenu(false, true);
                ((Button)Get<StackPanel>("FilterItems").Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(2500);
                if (browser == null || browser.CoreWebView2 == null)
                {
                    File.WriteAllText(path, Get<Grid>("MindHost").Children.OfType<TextBlock>().First().Text);
                    return;
                }
                var web = browser.CoreWebView2;
                for (int i = 0; i < 600; i++)
                {
                    var result = await web.ExecuteScriptAsync("window.report?.() || false");
                    File.WriteAllText(path, result);
                    if (result.Contains("\"ready\":true"))
                        break;
                    await Task.Delay(750);
                }
                await Task.Delay(1600);
                File.WriteAllText(path, await web.ExecuteScriptAsync("window.report?.() || false"));
                var visual = Get<Grid>("ActivitySheet");
                var image = new System.Windows.Media.Imaging.RenderTargetBitmap(600, 328, 96, 96, PixelFormats.Pbgra32);
                image.Render(visual);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                using (var output = File.Create(path + ".sheet.png")) encoder.Save(output);
                var png = await web.ExecuteScriptAsync("scene.toDataURL().split(',')[1]");
                File.WriteAllBytes(path + ".png", Convert.FromBase64String(png.Trim('"')));
                File.AppendAllText(path, "\n" + await web.ExecuteScriptAsync("window.testMind?.()"));
                await Task.Delay(1300);
                File.AppendAllText(path, "\n" + await web.ExecuteScriptAsync("window.report?.()"));
                OpenMenu(false, true);
                ((Button)Get<StackPanel>("FilterItems").Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                File.AppendAllText(path, "\nactivity=" + (browser == null && Get<StackPanel>("ActivityBody").IsVisible));
            }
            catch (Exception e)
            {
                File.AppendAllText(path, e.GetType().Name + " " + e.StackTrace);
            }
            finally
            {
                window.Close();
            }
        }
#endif
    }
}
