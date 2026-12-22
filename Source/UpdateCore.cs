// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CodexSwitch
{
    public sealed class UpdatePackage
    {
        public string Version { get; set; }
        public string Name { get; set; }
        public string Url { get; set; }
        public string Sha256 { get; set; }
        public long Size { get; set; }
    }

    public sealed class UpdateRelease
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public List<UpdateAsset> assets { get; set; }
    }

    public sealed class UpdateAsset
    {
        public string name { get; set; }
        public string browser_download_url { get; set; }
        public string digest { get; set; }
        public long size { get; set; }
        public string state { get; set; }
    }

    public static class UpdatePolicy
    {
        public const string Endpoint = "https://api.github.com/repos/2bekind/codex-switch/releases/latest";
        public const long MaximumSize = 134217728;
        public static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }
        public static string AssetName(bool x64) { return x64 ? "Codex.Switch.exe" : "Codex.Switch.x86.exe"; }
        public static Version ParseVersion(string value)
        {
            if (value == null || !Regex.IsMatch(value, @"^v?\d{1,5}\.\d{1,5}\.\d{1,5}(?:\.\d{1,5})?$")) return null;
            Version parsed;
            if (!Version.TryParse(value.TrimStart('v'), out parsed)) return null;
            return new Version(parsed.Major, parsed.Minor, parsed.Build, Math.Max(0, parsed.Revision));
        }
        public static UpdatePackage Select(string json, Version current, bool x64)
        {
            var release = new JavaScriptSerializer { MaxJsonLength = 2097152 }.Deserialize<UpdateRelease>(json);
            if (release == null || release.draft || release.prerelease) return null;
            var version = ParseVersion(release.tag_name);
            if (version == null || version <= current) return null;
            var matches = (release.assets ?? new List<UpdateAsset>()).Where(a => a.name == AssetName(x64)).ToArray();
            if (matches.Length != 1) return null;
            var asset = matches[0];
            var url = "https://github.com/2bekind/codex-switch/releases/download/" + release.tag_name + "/" + asset.name;
            if (asset.state != "uploaded" || asset.browser_download_url != url || asset.size < 1024 || asset.size > MaximumSize || asset.digest == null || !Regex.IsMatch(asset.digest, @"^sha256:[a-fA-F0-9]{64}$")) return null;
            return new UpdatePackage { Version = release.tag_name.TrimStart('v'), Name = asset.name, Url = url, Size = asset.size, Sha256 = asset.digest.Substring(7).ToLowerInvariant() };
        }
        public static bool Trusted(Uri uri)
        {
            return uri != null && uri.Scheme == "https" && uri.IsDefaultPort && String.IsNullOrEmpty(uri.UserInfo) && new[] { "api.github.com", "github.com", "release-assets.githubusercontent.com", "objects.githubusercontent.com" }.Contains(uri.Host);
        }
        public static string Digest(string path)
        {
            using (var hash = SHA256.Create()) using (var stream = File.OpenRead(path)) return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        public static void Verify(string path, UpdatePackage package, bool x64)
        {
            if (new FileInfo(path).Length != package.Size || Digest(path) != package.Sha256) throw new InvalidDataException("Update checksum mismatch");
            using (var stream = File.OpenRead(path)) using (var reader = new BinaryReader(stream))
            {
                if (reader.ReadUInt16() != 0x5A4D) throw new InvalidDataException("Invalid update executable");
                stream.Position = 0x3C;
                var offset = reader.ReadInt32();
                if (offset < 64 || offset > stream.Length - 26) throw new InvalidDataException("Invalid executable header");
                stream.Position = offset;
                if (reader.ReadUInt32() != 0x4550 || reader.ReadUInt16() != (x64 ? 0x8664 : 0x14c)) throw new InvalidDataException("Wrong update architecture");
            }
            var version = AssemblyName.GetAssemblyName(path).Version;
            if (version != ParseVersion(package.Version)) throw new InvalidDataException("Wrong update version");
        }
    }

    public sealed class UpdateClient : IDisposable
    {
        readonly HttpClient http;
        public UpdateClient() : this(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { }
        public UpdateClient(HttpMessageHandler handler)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("CodexSwitch/" + UpdatePolicy.Current.ToString(3));
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        }
        async Task<HttpResponseMessage> Open(string url, CancellationToken stop)
        {
            var uri = new Uri(url);
            for (int i = 0; i < 6; i++)
            {
                if (!UpdatePolicy.Trusted(uri)) throw new InvalidDataException("Untrusted update URL");
                var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
                int status = (int)response.StatusCode;
                if (status >= 300 && status <= 399 && response.Headers.Location != null)
                {
                    uri = new Uri(uri, response.Headers.Location); response.Dispose(); continue;
                }
                try { response.EnsureSuccessStatusCode(); }
                catch { response.Dispose(); throw; }
                return response;
            }
            throw new InvalidDataException("Too many update redirects");
        }
        public async Task<UpdatePackage> Check(CancellationToken stop)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(20));
                using (var response = await Open(UpdatePolicy.Endpoint, timeout.Token).ConfigureAwait(false))
                using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var output = new MemoryStream())
                {
                    var buffer = new byte[16384]; int count;
                    while ((count = await input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) > 0)
                    {
                        if (output.Length + count > 2097152) throw new InvalidDataException("Update metadata too large");
                        output.Write(buffer, 0, count);
                    }
                    return UpdatePolicy.Select(System.Text.Encoding.UTF8.GetString(output.ToArray()), UpdatePolicy.Current, IntPtr.Size == 8);
                }
            }
        }
        public async Task Download(UpdatePackage package, string path, IProgress<double> progress, CancellationToken stop)
        {
            if (package == null || UpdatePolicy.ParseVersion(package.Version) == null || package.Size < 1024 || package.Size > UpdatePolicy.MaximumSize || package.Sha256 == null || !Regex.IsMatch(package.Sha256, @"^[a-f0-9]{64}$") || package.Name != UpdatePolicy.AssetName(IntPtr.Size == 8) || UpdatePolicy.ParseVersion(package.Version) <= UpdatePolicy.Current || package.Url != "https://github.com/2bekind/codex-switch/releases/download/v" + package.Version + "/" + package.Name && package.Url != "https://github.com/2bekind/codex-switch/releases/download/" + package.Version + "/" + package.Name) throw new InvalidDataException("Invalid update package");
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                timeout.CancelAfter(TimeSpan.FromMinutes(5));
                try
                {
                    using (var response = await Open(package.Url, timeout.Token).ConfigureAwait(false))
                    using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                    {
                        if (response.Content.Headers.ContentLength.HasValue && response.Content.Headers.ContentLength.Value != package.Size) throw new InvalidDataException("Update size mismatch");
                        var buffer = new byte[65536]; long total = 0; int count;
                        while ((count = await input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) > 0)
                        {
                            total += count;
                            if (total > package.Size || total > UpdatePolicy.MaximumSize) throw new InvalidDataException("Update size exceeded");
                            await output.WriteAsync(buffer, 0, count, timeout.Token).ConfigureAwait(false);
                            if (progress != null) progress.Report((double)total / package.Size);
                        }
                        output.Flush(true);
                    }
                    await Task.Run(() => UpdatePolicy.Verify(path, package, IntPtr.Size == 8), stop).ConfigureAwait(false);
                }
                catch { try { File.Delete(path); } catch (IOException) { } throw; }
            }
        }
        public void Dispose() { http.Dispose(); }
    }
}
