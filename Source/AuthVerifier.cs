// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace CodexSwitch
{
    public interface IAuthVerifier
    {
        Task<byte[]> Verify(byte[] credentials);
    }

    public sealed class SignInRequiredException : InvalidOperationException
    {
        public SignInRequiredException() : base(Language.Text("Этот вход больше не действует. Нажми «Добавить» и войди заново именно в нужный аккаунт. Текущий Codex не закрыт.")) { }
    }

    // A successful authenticated usage response is reusable only for the exact same credentials.
    // Store just the digest in memory. Never reuse persisted quota data as sign-in proof.
    public sealed class RecentUsage
    {
        readonly System.Collections.Generic.Dictionary<string,DateTimeOffset> checks =
            new System.Collections.Generic.Dictionary<string,DateTimeOffset>();
        static string Digest(byte[] bytes)
        {
            using (var hash = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(bytes));
        }
        public void Remember(byte[] bytes) { Remember(bytes, DateTimeOffset.UtcNow); }
        internal void Remember(byte[] bytes, DateTimeOffset at)
        {
            if (checks.Count >= 128) checks.Clear();
            checks[Digest(bytes)] = at;
        }
        public void Forget(byte[] bytes) { checks.Remove(Digest(bytes)); }
        public IAuthVerifier WithFallback(string cli, string root, Func<byte[],Task> probe)
        {
            return new Checked(this, new OfficialAuthVerifier(cli, root), probe);
        }
        sealed class Checked : IAuthVerifier
        {
            readonly RecentUsage cache;
            readonly IAuthVerifier fallback;
            readonly Func<byte[],Task> probe;
            public Checked(RecentUsage cache, IAuthVerifier fallback, Func<byte[],Task> probe)
            { this.cache = cache; this.fallback = fallback; this.probe = probe; }
            public async Task<byte[]> Verify(byte[] credentials)
            {
                DateTimeOffset at;
                var now = DateTimeOffset.UtcNow;
                if (!OfficialAuthVerifier.Expiring(credentials, now.AddMinutes(1)))
                {
                    if (cache.checks.TryGetValue(Digest(credentials), out at) && now >= at && now - at <= TimeSpan.FromMinutes(5))
                        return (byte[])credentials.Clone();
                    try
                    {
                        await probe(credentials);
                        cache.Remember(credentials);
                        return (byte[])credentials.Clone();
                    }
                    catch (SignInRequiredException) { }
                }
                var verified = await fallback.Verify(credentials);
                cache.Remember(verified);
                return verified;
            }
        }
    }

    public sealed class OfficialAuthVerifier : IAuthVerifier
    {
        readonly string cli, root;
        public OfficialAuthVerifier(string cli, string root) { this.cli = cli; this.root = root; }
        public async Task<byte[]> Verify(byte[] credentials)
        {
            var expected = Identity.Read(credentials);
            var folder = Path.Combine(root, "verify-" + Guid.NewGuid().ToString("N"));
            Process child = null;
            try
            {
                Vault.AtomicWrite(Path.Combine(folder, "auth.json"), credentials);
                Vault.AtomicWrite(Path.Combine(folder, "config.toml"), Encoding.UTF8.GetBytes("cli_auth_credentials_store = \"file\"\n"));
                var start = new ProcessStartInfo(cli, "-c cli_auth_credentials_store=\"file\" app-server") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
                start.EnvironmentVariables["CODEX_HOME"] = folder;
                foreach (var key in new[] { "OPENAI_API_KEY", "CODEX_API_KEY", "CODEX_ACCESS_TOKEN", "OPENAI_ACCESS_TOKEN", "OPENAI_IDENTITY_TOKEN_FILE", "OPENAI_IDENTITY_PROVIDER_ID" }) start.EnvironmentVariables.Remove(key);
                child = new Process { StartInfo = start };
                child.ErrorDataReceived += (s, e) => { };
                if (!child.Start()) throw new InvalidOperationException(Language.Text("Не удалось проверить вход. Текущий Codex не закрыт. Попробуй ещё раз."));
                child.BeginErrorReadLine();
                child.StandardInput.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"codex_switch\",\"version\":\"1.9.1\"},\"capabilities\":{\"experimentalApi\":true}}}");
                var deadline = DateTime.UtcNow.AddSeconds(30);
                int consumed = 0;
                while (DateTime.UtcNow < deadline)
                {
                    var next = child.StandardOutput.ReadLineAsync();
                    var remaining = deadline - DateTime.UtcNow;
                    if (remaining <= TimeSpan.Zero || await Task.WhenAny(next, Task.Delay(remaining)) != next) break;
                    string line = await next;
                    if (line == null) break;
                    consumed += line.Length;
                    if (consumed > 4194304) break;
                    var message = Identity.Map(Identity.Json.DeserializeObject(line));
                    object request;
                    if (!message.TryGetValue("id", out request)) continue;
                    int id;
                    if (!Int32.TryParse(Convert.ToString(request), out id)) continue;
                    if (id == 1)
                    {
                        if (message.ContainsKey("error")) break;
                        child.StandardInput.WriteLine("{\"method\":\"initialized\"}");
                        child.StandardInput.WriteLine("{\"id\":2,\"method\":\"getAuthStatus\",\"params\":{\"includeToken\":true,\"refreshToken\":true}}");
                    }
                    if (id == 2)
                    {
                        if (message.ContainsKey("error"))
                        {
                            var error = Identity.Text(Identity.Map(message["error"]), "message");
                            if (Revoked(error)) throw new SignInRequiredException();
                            break;
                        }
                        object result;
                        var status = Identity.Map(message.TryGetValue("result", out result) ? result : null);
                        if (Identity.Text(status, "authMethod") != "chatgpt" || String.IsNullOrWhiteSpace(Identity.Text(status, "authToken"))) throw new SignInRequiredException();
                        var verified = LocalFiles.ReadBytes(Path.Combine(folder, "auth.json"));
                        try
                        {
                            if (Identity.Read(verified).Id != expected.Id) throw new InvalidOperationException(Language.Text("Проверка вернула другой аккаунт. Переключение отменено, текущий Codex не закрыт."));
                            return verified;
                        }
                        catch { Array.Clear(verified, 0, verified.Length); throw; }
                    }
                }
                throw new InvalidOperationException(Language.Text("Не удалось проверить вход. Текущий Codex не закрыт. Проверь подключение и повтори попытку."));
            }
            finally
            {
                if (child != null)
                {
                    try { if (!child.HasExited) { child.Kill(); child.WaitForExit(3000); } } catch (InvalidOperationException) { }
                    child.Dispose();
                }
                try
                {
                    var path = Path.GetFullPath(folder);
                    if (Path.GetDirectoryName(path) == Path.GetFullPath(root) && Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) Directory.Delete(path, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        public static bool Expiring(byte[] credentials, DateTimeOffset by)
        {
            // The unsigned expiry is a scheduling hint only. Codex verifies the actual sign-in.
            try
            {
                var doc = Identity.Map(Identity.Json.DeserializeObject(Encoding.UTF8.GetString(credentials).TrimStart('\uFEFF')));
                var token = Identity.Text(Identity.Map(doc["tokens"]), "access_token");
                var parts = token.Split('.');
                if (parts.Length != 3) return false;
                string body = parts[1].Replace('-', '+').Replace('_', '/');
                body = body.PadRight((body.Length + 3) / 4 * 4, '=');
                var claims = Identity.Map(Identity.Json.DeserializeObject(Encoding.UTF8.GetString(Convert.FromBase64String(body))));
                return Convert.ToInt64(claims["exp"]) <= by.ToUnixTimeSeconds();
            }
            catch { return false; }
        }
        public static bool Revoked(string value)
        {
            var text = (value ?? "").ToLowerInvariant();
            return text.Contains("refresh_token_revoked") || text.Contains("refresh_token_reused") || text.Contains("refresh_token_expired") || text.Contains("invalid_grant") || text.Contains("token was revoked") || text.Contains("token has been revoked") || text.Contains("token was invalidated") || text.Contains("sign in again") || text.Contains("logged out or signed in to another account");
        }
    }
}
