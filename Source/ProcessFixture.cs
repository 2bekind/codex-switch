// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

static class ProcessFixture
{
    public static void Main(string[] args)
    {
        if (args.Length == 1)
        {
            try { using (var parent = Process.GetProcessById(Int32.Parse(args[0]))) parent.WaitForExit(); }
            catch (ArgumentException) { }
            return;
        }
        var root = AppDomain.CurrentDomain.BaseDirectory;
        var name = Path.GetFileNameWithoutExtension(Process.GetCurrentProcess().MainModule.FileName);
        if (name == "ChatGPT")
        {
            foreach (var child in new[] { "codex", "survivor" })
            {
                var p = Process.Start(new ProcessStartInfo(Path.Combine(root, child + ".exe")) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root });
                File.WriteAllText(Path.Combine(root, child + ".pid"), p.Id.ToString());
            }
            for (int i = 0; i < 4; i++)
            {
                var p = Process.Start(new ProcessStartInfo(Path.Combine(root, "ChatGPT.exe"), Process.GetCurrentProcess().Id.ToString()) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root });
                File.WriteAllText(Path.Combine(root, "ui-" + i + ".pid"), p.Id.ToString());
            }
            File.WriteAllText(Path.Combine(root, "ready"), "ready");
        }
        while (true) Thread.Sleep(1000);
    }
}
