// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CodexSwitch
{
    public sealed class UpdateRequest
    {
        public string Target { get; set; }
        public int Parent { get; set; }
        public long Started { get; set; }
        public UpdatePackage Package { get; set; }
    }

    public static class UpdateInstaller
    {
        public static string Root { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexSwitch", "updates"); } }
        public static string CreateStage()
        {
            string path = Path.Combine(Root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path); return path;
        }
        static bool StagePath(string path)
        {
            Guid id;
            return Path.GetFullPath(Path.GetDirectoryName(path)).Equals(Path.GetFullPath(Root), StringComparison.OrdinalIgnoreCase) && Guid.TryParseExact(Path.GetFileName(path), "N", out id) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
        }
        public static async Task Prepare(string folder, UpdatePackage package)
        {
            if (!StagePath(folder)) throw new InvalidDataException("Invalid update folder");
            var target = Assembly.GetExecutingAssembly().Location;
            var probe = Path.Combine(Path.GetDirectoryName(target), ".codex-switch-" + Guid.NewGuid().ToString("N"));
            using (File.Create(probe)) { }
            File.Delete(probe);
            var parent = Process.GetCurrentProcess();
            var request = new UpdateRequest { Target = target, Parent = parent.Id, Started = parent.StartTime.ToUniversalTime().Ticks, Package = package };
            File.WriteAllText(Path.Combine(folder, "request.json"), new JavaScriptSerializer().Serialize(request), Encoding.UTF8);
            var helper = Path.Combine(folder, "Codex Switch Update.exe");
            File.Copy(target, helper, false);
            int id = Launch(helper, "--apply-update \"" + Path.Combine(folder, "request.json") + "\"");
            for (int i = 0; i < 100; i++)
            {
                if (File.Exists(Path.Combine(folder, "ready"))) return;
                await Task.Delay(100);
                try { using (var process = Process.GetProcessById(id)) if (process.HasExited) break; }
                catch (ArgumentException) { break; }
            }
            File.WriteAllText(Path.Combine(folder, "cancel"), "");
            throw new IOException("Update installer did not start");
        }
        public static bool Handle(string[] args)
        {
            if (args.Length != 2 || args[0] != "--apply-update") return false;
            try { Apply(args[1]); }
            catch (Exception ex)
            {
                try
                {
                    var folder = Path.GetDirectoryName(Path.GetFullPath(args[1]));
                    if (StagePath(folder)) File.WriteAllText(Path.Combine(folder, "failure"), ex.GetType().Name + ": " + ex.Message);
                }
                catch { }
            }
            return true;
        }
        static int Launch(string path, string args)
        {
            using (var child = Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(path) })) return child.Id;
        }
        static void Apply(string path)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!StagePath(folder) || Path.GetFileName(path) != "request.json" || !Path.GetFullPath(Assembly.GetExecutingAssembly().Location).Equals(Path.Combine(folder, "Codex Switch Update.exe"), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid installer location");
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > TimeSpan.FromMinutes(10)) return;
            var request = new JavaScriptSerializer().Deserialize<UpdateRequest>(File.ReadAllText(path));
            string package = Path.Combine(folder, "package.exe");
            if (request == null || request.Package == null || !Path.IsPathRooted(request.Target) || !File.Exists(request.Target) || !request.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
            UpdatePolicy.Verify(package, request.Package, IntPtr.Size == 8);
            if (UpdatePolicy.ParseVersion(request.Package.Version) <= AssemblyName.GetAssemblyName(request.Target).Version) return;
            using (var parent = Process.GetProcessById(request.Parent))
            {
                if (parent.StartTime.ToUniversalTime().Ticks != request.Started) throw new InvalidDataException("Installer parent start time mismatch");
                if (!Path.GetFullPath(parent.MainModule.FileName).Equals(Path.GetFullPath(request.Target), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Installer parent path mismatch");
                File.WriteAllText(Path.Combine(folder, "ready"), "");
                if (!parent.WaitForExit(60000)) return;
            }
            if (File.Exists(Path.Combine(folder, "cancel"))) return;
            string token = Path.GetFileName(folder);
            string staged = Path.Combine(Path.GetDirectoryName(request.Target), ".codex-switch-" + token + ".exe");
            string backup = staged + ".previous";
            bool replaced = false;
            int launched = 0;
            try
            {
                File.Copy(package, staged, false);
                UpdatePolicy.Verify(staged, request.Package, IntPtr.Size == 8);
                File.Replace(staged, request.Target, backup, true); replaced = true;
                launched = Launch(request.Target, "--standalone --update-complete " + token);
                for (int i = 0; i < 450; i++)
                {
                    if (File.Exists(Path.Combine(folder, "complete"))) { File.Delete(backup); return; }
                    Thread.Sleep(100);
                    try { using (var child = Process.GetProcessById(launched)) if (child.HasExited) break; }
                    catch (ArgumentException) { break; }
                }
                throw new IOException("Updated application did not become ready");
            }
            catch
            {
                if (replaced && File.Exists(backup))
                {
                    if (launched != 0)
                    {
                        try
                        {
                            using (var child = Process.GetProcessById(launched))
                            {
                                if (Path.GetFullPath(child.MainModule.FileName).Equals(Path.GetFullPath(request.Target), StringComparison.OrdinalIgnoreCase)) { child.Kill(); child.WaitForExit(10000); }
                            }
                        }
                        catch (ArgumentException) { }
                    }
                    File.Replace(backup, request.Target, null, true);
                }
                Launch(request.Target, "--standalone");
            }
            finally
            {
                try { File.Delete(staged); File.Delete(package); } catch (IOException) { }
            }
        }
        public static void Acknowledge(string[] args)
        {
            if (args.Length != 3 || args[0] != "--standalone" || args[1] != "--update-complete") return;
            Guid token;
            if (!Guid.TryParseExact(args[2], "N", out token)) return;
            string folder = Path.Combine(Root, args[2]);
            try
            {
                if (!Directory.Exists(folder) || !StagePath(folder)) return;
                var request = new JavaScriptSerializer().Deserialize<UpdateRequest>(File.ReadAllText(Path.Combine(folder, "request.json")));
                if (request.Target.Equals(Assembly.GetExecutingAssembly().Location, StringComparison.OrdinalIgnoreCase) && UpdatePolicy.ParseVersion(request.Package.Version) == UpdatePolicy.Current) File.WriteAllText(Path.Combine(folder, "complete"), "");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
