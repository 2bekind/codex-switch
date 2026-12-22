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
        public static bool Revoked(string value)
        {
            var text = (value ?? "").ToLowerInvariant();
            return text.Contains("refresh_token_revoked") || text.Contains("refresh_token_reused") || text.Contains("refresh_token_expired") || text.Contains("invalid_grant") || text.Contains("token was revoked") || text.Contains("token has been revoked") || text.Contains("token was invalidated") || text.Contains("sign in again") || text.Contains("logged out or signed in to another account");
        }
    }
}
