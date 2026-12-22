// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using CodexSwitch;
#if NEW_VERSION
[assembly: AssemblyVersion("1.11.0.0")]
#else
[assembly: AssemblyVersion("1.10.0.0")]
#endif
class UpdateFixture
{
    static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static int Run(string[] args)
    {
        if (UpdateInstaller.Handle(args)) return 0;
        if (args.Length == 2 && args[0] == "--host")
        {
            var package = new JavaScriptSerializer().Deserialize<UpdatePackage>(File.ReadAllText(Path.Combine(args[1], "fixture.json")));
            UpdateInstaller.Prepare(args[1], package).GetAwaiter().GetResult();
            return 0;
        }
#if FAIL_NEW
        return 0;
#else
        UpdateInstaller.Acknowledge(args);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "running-version"), UpdatePolicy.Current.ToString(3));
        Thread.Sleep(1000);
        return 0;
#endif
    }
}
