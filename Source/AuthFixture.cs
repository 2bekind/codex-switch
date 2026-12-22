// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Web.Script.Serialization;

class AuthFixture
{
    static void Main()
    {
        var json = new JavaScriptSerializer();
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            var message = json.DeserializeObject(line) as System.Collections.Generic.Dictionary<string, object>;
            object request;
            if (message == null || !message.TryGetValue("id", out request)) continue;
            var id = Convert.ToInt32(request);
            if (id == 1) { Console.WriteLine("{\"id\":1,\"result\":{}}"); continue; }
            if (id != 2) continue;
            var mode = Environment.GetEnvironmentVariable("CODEX_SWITCH_FIXTURE");
            if (mode == "revoked") Console.WriteLine("{\"id\":2,\"error\":{\"code\":-32000,\"message\":\"refresh_token_revoked: sign in again\"}}");
            else if (mode == "network") Console.WriteLine("{\"id\":2,\"error\":{\"code\":-32000,\"message\":\"connection timed out\"}}");
            else if (mode == "missing") Console.WriteLine("{\"id\":2,\"result\":{\"authMethod\":\"chatgpt\",\"authToken\":null}}");
            else
            {
                var args = message["params"] as System.Collections.Generic.Dictionary<string, object>;
                if (args == null || !Object.Equals(args["refreshToken"], true)) throw new Exception("Refresh was not requested");
                var folder = Environment.GetEnvironmentVariable("CODEX_HOME");
                var target = Path.Combine(folder, "auth.json");
                File.WriteAllText(Path.Combine(folder, "protocol-ok"), "ok");
                Console.WriteLine("{\"id\":2,\"result\":{\"authMethod\":\"chatgpt\",\"authToken\":\"fixture-only\"}}");
            }
        }
    }
}
