// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using CodexSwitch;

static class ProcessRegression
{
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]);
        Process parent = null, backend = null, survivor = null, detached = null;
        Process[] windows = new Process[0];
        try
        {
            parent = Process.Start(new ProcessStartInfo(Path.Combine(root, "ChatGPT.exe")) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root });
            var until = DateTime.UtcNow.AddSeconds(5);
            while (!File.Exists(Path.Combine(root, "ready")) && DateTime.UtcNow < until) Thread.Sleep(50);
            backend = Process.GetProcessById(Int32.Parse(File.ReadAllText(Path.Combine(root, "codex.pid"))));
            survivor = Process.GetProcessById(Int32.Parse(File.ReadAllText(Path.Combine(root, "survivor.pid"))));
            windows = Directory.GetFiles(root, "ui-*.pid").Select(file => Process.GetProcessById(Int32.Parse(File.ReadAllText(file)))).ToArray();
            var runtime = new Installation { Exe = Path.Combine(root, "ChatGPT.exe"), Cli = Path.Combine(root, "codex.exe"), AppId = "fixture" };
            if (!runtime.Running()) throw new Exception("Fixture was not detected");
            detached = Process.GetProcessById(Standalone.Launch(Path.Combine(root, "survivor.exe"), ""));
            runtime.Stop().GetAwaiter().GetResult();
            if (detached.HasExited) throw new Exception("Independent helper did not survive shutdown");
            using (var query = new System.Management.ManagementObjectSearcher("SELECT ParentProcessId FROM Win32_Process WHERE ProcessId = " + detached.Id))
            using (var rows = query.Get())
                foreach (System.Management.ManagementObject row in rows)
                    using (var owner = Process.GetProcessById(Convert.ToInt32(row["ParentProcessId"])))
                        if (!owner.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) throw new Exception("Helper is not owned by Explorer");
            Console.WriteLine("PASS: independent helper is owned by Explorer and survives Codex shutdown");
            parent.Refresh(); backend.Refresh(); survivor.Refresh();
            if (!parent.HasExited || !backend.HasExited || survivor.HasExited || runtime.Running()) throw new Exception("Unexpected process state");
            if (windows.Any(p => !p.WaitForExit(3000))) throw new Exception("UI child remained alive");
            Console.WriteLine("PASS: Codex UI and its backend stop; descendant switcher remains alive");
            Console.WriteLine("PASS: UI children exiting during shutdown do not abort switching");
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex); return 1; }
        finally
        {
            foreach (var p in new[] { parent, backend, survivor, detached }.Concat(windows))
                if (p != null) { try { if (!p.HasExited) p.Kill(); } catch { } p.Dispose(); }
        }
    }
}
