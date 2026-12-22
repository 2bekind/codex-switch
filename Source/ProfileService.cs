// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Globalization;

namespace CodexSwitch
{
    public sealed class ProfileService
    {
        static ProfileService()
        {
            if (ServicePointManager.SecurityProtocol != (SecurityProtocolType)0 && (ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) == 0) ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        }
        const string Endpoint = "https://chatgpt.com/backend-api/wham/profiles/me";
        static object Field(Dictionary<string, object> data, string key) { object value; return data.TryGetValue(key, out value) ? value : null; }
        static double? Number(Dictionary<string, object> data, string key)
        {
            object value = Field(data, key);
            if (value == null || value is bool) return null;
            double number;
            return Double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out number) && !Double.IsNaN(number) && !Double.IsInfinity(number) ? (double?)number : null;
        }
        static void Windows(List<UsageWindow> result, Dictionary<string, object> rate, string feature, DateTimeOffset now)
        {
            foreach (var key in new[] { "primary_window", "secondary_window" })
            {
                var window = Identity.Map(Field(rate, key));
                var used = Number(window, "used_percent");
                if (!used.HasValue || used < 0 || used > 100) continue;
                var seconds = Number(window, "limit_window_seconds");
                var reset = Number(window, "reset_at");
                var after = Number(window, "reset_after_seconds");
                result.Add(new UsageWindow { Feature = feature, UsedPercent = used.Value, WindowSeconds = seconds.HasValue && seconds >= 0 && seconds < Int32.MaxValue ? (long)seconds.Value : 0, ResetAt = reset.HasValue && reset > 0 && reset < 253402300800 ? (long)reset.Value : after.HasValue && after >= 0 && after < Int32.MaxValue ? now.ToUnixTimeSeconds() + (long)after.Value : 0 });
            }
        }
        public static UsageSnapshot ParseUsage(string json, DateTimeOffset now)
        {
            var data = Identity.Map(Identity.Json.DeserializeObject(json));
            var windows = new List<UsageWindow>();
            var rate = Identity.Map(Field(data, "rate_limit"));
            Windows(windows, rate, "", now);
            var main = new List<UsageWindow>(windows);
            int expected = (Field(rate, "primary_window") == null ? 0 : 1) + (Field(rate, "secondary_window") == null ? 0 : 1);
            if (main.Count != expected) main.Clear();
            var additional = Field(data, "additional_rate_limits") as object[];
            if (additional != null) foreach (var item in additional)
            {
                var extra = Identity.Map(item);
                string feature = Identity.Text(extra, "limit_name");
                if (String.IsNullOrWhiteSpace(feature)) feature = Identity.Text(extra, "metered_feature");
                Windows(windows, Identity.Map(Field(extra, "rate_limit")), feature, now);
            }
            var credits = Identity.Map(Field(data, "rate_limit_reset_credits"));
            var count = Number(credits, "available_count");
            int? available = count.HasValue && count >= 0 && count <= Int32.MaxValue && count.Value == Math.Truncate(count.Value) ? (int?)count.Value : null;
            return new UsageSnapshot { Main = main, Allowed = Field(rate, "allowed") as bool?, Reached = Field(rate, "limit_reached") as bool?, Plan = Identity.Text(data, "plan_type"), Windows = windows, AvailableResets = available };
        }
        public async Task<UsageSnapshot> ReadUsage(byte[] credentials, CancellationToken cancellation)
        {
            var auth = Identity.Map(Identity.Json.DeserializeObject(Encoding.UTF8.GetString(credentials).TrimStart('\uFEFF')));
            var tokens = Identity.Map(Field(auth, "tokens"));
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false })
            using (var http = new HttpClient(handler))
            using (var request = new HttpRequestMessage(HttpMethod.Get, "https://chatgpt.com/backend-api/wham/usage"))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                request.Headers.UserAgent.ParseAdd("codex-cli");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Identity.Text(tokens, "access_token"));
                request.Headers.Add("ChatGPT-Account-Id", Identity.Text(tokens, "account_id"));
                request.Headers.Accept.ParseAdd("application/json");
                using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token))
                {
                    if ((int)response.StatusCode == 429 || (!response.IsSuccessStatusCode && response.Headers.RetryAfter != null))
                    {
                        var retry = response.Headers.RetryAfter;
                        var delay = retry == null ? TimeSpan.FromMinutes(2) : retry.Delta ?? (retry.Date.GetValueOrDefault() - DateTimeOffset.UtcNow);
                        throw new UsageThrottle(delay);
                    }
                    if (response.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidOperationException(Language.Text("Войди снова"));
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException(Language.Text("Нет данных"));
                    var bytes = await LimitedBytes(response, timeout.Token);
                    return ParseUsage(Encoding.UTF8.GetString(bytes), DateTimeOffset.UtcNow);
                }
            }
        }
        public static bool AllowedImage(Uri uri)
        {
            if (uri == null || uri.Scheme != "https" || uri.UserInfo.Length != 0 || !uri.IsDefaultPort) return false;
            var host = uri.DnsSafeHost.ToLowerInvariant();
            return host == "chatgpt.com" || host == "cdn.openai.com" || host == "cdn.auth0.com" || host.EndsWith(".oaiusercontent.com") || host.EndsWith(".oaistatic.com") || host.EndsWith(".blob.core.windows.net");
        }
        internal static async Task<byte[]> LimitedBytes(HttpResponseMessage response, CancellationToken cancellation)
        {
            const int limit = 2097152;
            if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException("Profile response too large");
            using (var source = await response.Content.ReadAsStreamAsync())
            using (var output = new MemoryStream())
            {
                var buffer = new byte[8192];
                int count;
                while ((count = await source.ReadAsync(buffer, 0, buffer.Length, cancellation)) > 0)
                { if (output.Length + count > limit) throw new InvalidDataException("Profile response too large"); output.Write(buffer, 0, count); }
                return output.ToArray();
            }
        }
        public async Task<string> ReadAvatar(byte[] credentials, string root, CancellationToken cancellation)
        {
            var identity = Identity.Read(credentials);
            var auth = Identity.Map(Identity.Json.DeserializeObject(Encoding.UTF8.GetString(credentials).TrimStart('\uFEFF')));
            var tokens = Identity.Map(auth["tokens"]);
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false })
            using (var http = new HttpClient(handler))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                string imageUrl;
                using (var request = new HttpRequestMessage(HttpMethod.Get, Endpoint))
                {
                    request.Headers.UserAgent.ParseAdd("CodexSwitch/1.2");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Identity.Text(tokens, "access_token"));
                    request.Headers.Add("ChatGPT-Account-Id", Identity.Text(tokens, "account_id"));
                    using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token))
                    {
                        if (!response.IsSuccessStatusCode) return null;
                        var bytes = await LimitedBytes(response, timeout.Token);
                        var data = Identity.Map(Identity.Json.DeserializeObject(Encoding.UTF8.GetString(bytes)));
                        var profile = Identity.Map(data.ContainsKey("profile") ? data["profile"] : null);
                        imageUrl = Identity.Text(profile, "profile_picture_url");
                    }
                }
                if (String.IsNullOrWhiteSpace(imageUrl)) return "";
                Uri image;
                if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out image) || !AllowedImage(image)) return null;
                for (int redirect = 0; redirect < 4; redirect++)
                using (var request = new HttpRequestMessage(HttpMethod.Get, image))
                {
                    request.Headers.Accept.ParseAdd("image/png,image/jpeg,image/*;q=0.8");
                    if (image.Host == "chatgpt.com" && image.AbsolutePath.StartsWith("/backend-api/", StringComparison.Ordinal))
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Identity.Text(tokens, "access_token"));
                        request.Headers.Add("ChatGPT-Account-Id", Identity.Text(tokens, "account_id"));
                    }
                    using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token))
                    {
                        if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                        {
                            var next = response.Headers.Location;
                            if (next == null) return null;
                            image = next.IsAbsoluteUri ? next : new Uri(image, next);
                            if (!AllowedImage(image)) return null;
                            continue;
                        }
                        if (!response.IsSuccessStatusCode) return null;
                        var bytes = await LimitedBytes(response, timeout.Token);
                        byte[] png;
                        using (var stream = new MemoryStream(bytes))
                        using (var bitmap = System.Drawing.Image.FromStream(stream))
                        using (var output = new MemoryStream())
                        { if (bitmap.Width > 4096 || bitmap.Height > 4096) return null; bitmap.Save(output, System.Drawing.Imaging.ImageFormat.Png); png = output.ToArray(); }
                        string digest;
                        using (var sha = SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(png)).Replace("-", "").Substring(0, 12);
                        var directory = Path.Combine(root, "avatars");
                        Directory.CreateDirectory(directory);
                        var path = Path.Combine(directory, identity.Id + "-" + digest + ".png");
                        if (!File.Exists(path)) Vault.AtomicWrite(path, png);
                        return path;
                    }
                }
                return null;
            }
        }
    }
}
