// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using CodexSwitch;
[assembly: AssemblyVersion("1.10.0.0")]
class UpdateTests
{
    static int total;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); total++; Console.WriteLine("PASS: " + label); }
    static string Json(string tag, string assets, string flags = "\"draft\":false,\"prerelease\":false") { return "{\"tag_name\":\"" + tag + "\"," + flags + ",\"assets\":[" + assets + "]}"; }
    static string Asset(string name, string version = "v1.11.0", string digest = null, string host = "github.com") { return "{\"name\":\"" + name + "\",\"state\":\"uploaded\",\"size\":1024,\"digest\":\"sha256:" + (digest ?? new string('0', 64)) + "\",\"browser_download_url\":\"https://" + host + "/2bekind/codex-switch/releases/download/" + version + "/" + name + "\"}"; }
    sealed class Network : HttpMessageHandler
    {
        public byte[] Body; public string Redirect;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            if (Redirect != null) { var response = new HttpResponseMessage(HttpStatusCode.Redirect); response.Headers.Location = new Uri(Redirect); return Task.FromResult(response); }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Body) });
        }
    }
    static bool Reject(Action action) { try { action(); return false; } catch { return true; } }
    static int Main(string[] args)
    {
        try { Run(args[0]).GetAwaiter().GetResult(); Console.WriteLine("UPDATE TOTAL " + total); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static async Task Run(string root)
    {
        var current = new Version(1, 10, 0, 0);
        var metadata = Json("v1.11.0", Asset("Codex.Switch.exe") + "," + Asset("Codex.Switch.x86.exe"));
        Check(UpdatePolicy.Select(metadata, current, true).Name == "Codex.Switch.exe", "x64 selects x64 asset");
        Check(UpdatePolicy.Select(metadata, current, false).Name == "Codex.Switch.x86.exe", "x86 remains x86 on a 64-bit OS");
        Check(UpdatePolicy.Select(metadata, new Version(1, 11, 0, 0), true) == null, "same version ignored");
        Check(UpdatePolicy.Select(metadata, new Version(2, 0, 0, 0), true) == null, "downgrade ignored");
        Check(UpdatePolicy.Select(Json("v1.11.0", Asset("Codex.Switch.exe", "v1.11.0")), current, true) != null, "numeric version ordering");
        Check(UpdatePolicy.Select(Json("v1.11.0-beta", Asset("Codex.Switch.exe")), current, true) == null, "nonstable tag ignored");
        Check(UpdatePolicy.Select(Json("v1.11.0", Asset("Codex.Switch.exe"), "\"draft\":true,\"prerelease\":false"), current, true) == null, "draft ignored");
        Check(UpdatePolicy.Select(Json("v1.11.0", Asset("Codex.Switch.exe"), "\"draft\":false,\"prerelease\":true"), current, true) == null, "prerelease ignored");
        Check(UpdatePolicy.Select(Json("v1.11.0", Asset("Codex.Switch.x86.exe")), current, true) == null, "missing architecture ignored");
        Check(UpdatePolicy.Select(Json("v1.11.0", Asset("Codex.Switch.exe") + "," + Asset("Codex.Switch.exe")), current, true) == null, "ambiguous asset ignored");
        Check(UpdatePolicy.Select(Json("v1.11.0", Asset("Codex.Switch.exe", digest: "bad")), current, true) == null, "missing SHA-256 rejected");
        Check(UpdatePolicy.Select(Json("v1.11.0", Asset("Codex.Switch.exe", host: "example.com")), current, true) == null, "foreign asset URL rejected");
        Check(!UpdatePolicy.Trusted(new Uri("http://github.com/file")) && !UpdatePolicy.Trusted(new Uri("https://github.com.evil.test/file")) && !UpdatePolicy.Trusted(new Uri("https://github.com:444/file")), "insecure download URLs rejected");
        var valid = Path.Combine(root, "new.exe");
        var package = new UpdatePackage { Version = "1.11.0", Name = UpdatePolicy.AssetName(IntPtr.Size == 8), Url = "https://github.com/2bekind/codex-switch/releases/download/v1.11.0/" + UpdatePolicy.AssetName(IntPtr.Size == 8), Size = new FileInfo(valid).Length, Sha256 = UpdatePolicy.Digest(valid) };
        UpdatePolicy.Verify(valid, package, IntPtr.Size == 8); Check(true, "executable checksum, architecture and version verified");
        Check(Reject(() => UpdatePolicy.Verify(valid, package, IntPtr.Size != 8)), "wrong executable architecture rejected");
        var bad = new UpdatePackage { Version = "1.11.0", Size = package.Size, Sha256 = new string('0', 64) };
        Check(Reject(() => UpdatePolicy.Verify(valid, bad, IntPtr.Size == 8)), "tampered executable rejected");
        using (var client = new UpdateClient(new Network { Body = File.ReadAllBytes(valid) }))
        {
            var path = Path.Combine(root, "download.exe");
            await client.Download(package, path, null, CancellationToken.None);
            Check(File.Exists(path) && UpdatePolicy.Digest(path) == package.Sha256, "verified streaming download");
        }
        using (var client = new UpdateClient(new Network { Body = Encoding.UTF8.GetBytes("incomplete") }))
        {
            var path = Path.Combine(root, "incomplete.exe"); bool rejected = false;
            try { await client.Download(package, path, null, CancellationToken.None); } catch { rejected = true; }
            Check(rejected && !File.Exists(path), "incomplete download removed without touching installed app");
        }
        using (var client = new UpdateClient(new Network { Body = File.ReadAllBytes(valid), Redirect = "https://example.com/update.exe" }))
        {
            bool rejected = false; try { await client.Download(package, Path.Combine(root, "redirect.exe"), null, CancellationToken.None); } catch { rejected = true; }
            Check(rejected, "foreign redirect rejected");
        }
        await Lifecycle(root, "success", valid, package, "1.11.0");
        var crash = Path.Combine(root, "crash.exe");
        var crashPackage = new UpdatePackage { Version = "1.11.0", Name = package.Name, Url = package.Url, Size = new FileInfo(crash).Length, Sha256 = UpdatePolicy.Digest(crash) };
        await Lifecycle(root, "rollback", crash, crashPackage, "1.10.0");
    }
    static async Task Lifecycle(string root, string kind, string payload, UpdatePackage package, string expected)
    {
        var dir = Path.Combine(root, kind); Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, "Codex Switch.exe"); File.Copy(Path.Combine(root, "old.exe"), target);
        var data = Path.Combine(dir, "accounts.json"); File.WriteAllText(data, "fixture-data");
        var stage = UpdateInstaller.CreateStage(); File.Copy(payload, Path.Combine(stage, "package.exe"));
        File.WriteAllText(Path.Combine(stage, "fixture.json"), new JavaScriptSerializer().Serialize(package));
        using (var process = Process.Start(new ProcessStartInfo(target, "--host \"" + stage + "\"") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden }))
        {
            for (int i = 0; i < 250 && !File.Exists(Path.Combine(dir, "running-version")); i++) await Task.Delay(100);
            Check(File.Exists(Path.Combine(dir, "running-version")) && File.ReadAllText(Path.Combine(dir, "running-version")) == expected, kind + " launches expected version");
            Check(AssemblyName.GetAssemblyName(target).Version.ToString(3) == expected, kind + " leaves correct installed executable");
            Check(File.ReadAllText(data) == "fixture-data", kind + " preserves account data");
        }
        await Task.Delay(1300);
    }
}
