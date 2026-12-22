// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Linq;
using System.Text;
using CodexSwitch;

class AuthProtocolTests
{
    static int Main(string[] args)
    {
        try
        {
            var root = Path.GetFullPath(args[0]);
            var folder = Path.Combine(root, "vault");
            var vault = new Vault(folder, Path.Combine(root, "live", "auth.json"));
            string payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"sub\":\"test-user\"}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var data = Encoding.UTF8.GetBytes("{\"auth_mode\":\"chatgpt\",\"tokens\":{\"access_token\":\"test\",\"refresh_token\":\"test\",\"account_id\":\"test\",\"id_token\":\"e30." + payload + ".sig\"}}");
            var verifier = new OfficialAuthVerifier(Path.Combine(root, "AuthFixture.exe"), folder);
            foreach (string mode in new[] { "valid", "revoked", "missing", "network" })
            {
                Environment.SetEnvironmentVariable("CODEX_SWITCH_FIXTURE", mode);
                bool rejected = false, signIn = false;
                try
                {
                    var result = verifier.Verify(data).GetAwaiter().GetResult();
                    if (mode != "valid" || !result.SequenceEqual(data)) throw new Exception("Unexpected result");
                }
                catch (SignInRequiredException) { rejected = true; signIn = true; }
                catch (InvalidOperationException) { rejected = true; }
                if (mode == "valid" ? rejected : !rejected || ((mode == "revoked" || mode == "missing") != signIn)) throw new Exception("Incorrect error classification");
                if (Directory.GetDirectories(folder, "verify-*").Length != 0) throw new Exception("Temporary credentials left behind");
                Console.WriteLine("PASS: official auth protocol " + mode + " and credential cleanup");
            }
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex.GetType().Name); return 1; }
        finally { Environment.SetEnvironmentVariable("CODEX_SWITCH_FIXTURE", null); }
    }
}
