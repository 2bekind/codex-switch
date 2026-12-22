// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace CodexSwitch
{
    internal sealed class ActivityHistory
    {
        sealed class Record
        {
            public DateTimeOffset timestamp { get; set; }
            public string type { get; set; }
            public Payload payload { get; set; }
        }
        sealed class Payload
        {
            public string type { get; set; }
            public string model {get;set;}
            public string creator_account_id { get; set; }
            public string creator_user_id { get; set; }
            public Info info { get; set; }
        }
        sealed class Info
        {
            public Usage total_token_usage { get; set; }
            public Usage last_token_usage { get; set; }
        }
        sealed class Usage
        {
            public long total_tokens {get;set;}
            public long input_tokens {get;set;}
            public long cached_input_tokens {get;set;}
            public long cache_write_input_tokens {get;set;}
            public long output_tokens {get;set;}
        }
        sealed class Entry { public DateTime Day; public string Model; public Usage Tokens; }
        public class Amount
        {
            public decimal Dollars;
            public bool Missing;
            public void Add(Amount other) { if(other!=null) { Dollars+=other.Dollars; Missing|=other.Missing; } }
        }
        public readonly Dictionary<string,Dictionary<DateTime,Amount>> Costs = new Dictionary<string,Dictionary<DateTime,Amount>>();
        readonly List<Log> current = new List<Log>();
        public void Reprice(ActivityRates rates)
        {
            Costs.Clear();
            foreach(var log in current)
            {
                string key=log.Owner ?? "?";
                if (!Costs.ContainsKey(key)) Costs[key]=new Dictionary<DateTime,Amount>();
                foreach(var e in log.Entries)
                {
                    var u=e.Tokens;
                    decimal? cost=u==null ? null : rates.Cost(e.Model,u.input_tokens,u.cached_input_tokens,u.cache_write_input_tokens,u.output_tokens);
                    foreach(var id in new[]{key,""})
                    {
                        if (!Costs.ContainsKey(id)) Costs[id]=new Dictionary<DateTime,Amount>();
                        var days=Costs[id];
                        if(!days.ContainsKey(e.Day)) days[e.Day]=new Amount();
                        if(cost.HasValue) days[e.Day].Dollars+=cost.Value;
                        else days[e.Day].Missing=true;
                    }
                }
            }
        }
        sealed class Log
        {
            public string Owner, Model;
            public readonly List<Entry> Entries = new List<Entry>();
            public long Size, Offset, Total;
            public DateTime Modified;
            public readonly Dictionary<DateTime,long> Days = new Dictionary<DateTime,long>();
        }
        readonly Dictionary<string,Log> cache = new Dictionary<string,Log>(StringComparer.OrdinalIgnoreCase);
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly byte[] buffer = new byte[131072], line = new byte[65536];
        public Dictionary<string,Dictionary<DateTime,long>> Accounts { get; private set; }
        public bool Partial { get; private set; }

        void ReadEvent(Log log, int count)
        {
            if (count == 0) return;
            var header = Encoding.UTF8.GetString(line,0,Math.Min(256,count));
            if (!header.Contains("\"turn_context\"") && !header.Contains("\"token_count\"") && !header.Contains("\"session_meta\"")) return;
            try
            {
                var item = json.Deserialize<Record>(Encoding.UTF8.GetString(line,0,count));
                if (item == null || item.payload == null) return;
                if (item.type == "turn_context") { log.Model=item.payload.model; return; }
                if (item.type == "session_meta")
                {
                    if (!String.IsNullOrEmpty(item.payload.creator_account_id) && !String.IsNullOrEmpty(item.payload.creator_user_id))
                        log.Owner = Identity.AccountKey(item.payload.creator_account_id,item.payload.creator_user_id);
                    return;
                }
                if (item.type != "event_msg" || item.payload.type != "token_count") return;
                var info = item.payload.info;
                if (info == null || info.total_token_usage == null) return;
                long total = info.total_token_usage.total_tokens;
                long value = total - log.Total;
                if ((value < 0 || log.Total == 0) && info.last_token_usage != null) value = info.last_token_usage.total_tokens;
                log.Total = total;
                if (value <= 0 || item.timestamp == default(DateTimeOffset)) return;
                var date = item.timestamp.LocalDateTime.Date;
                var last=info.last_token_usage;
                log.Entries.Add(new Entry { Day=date, Model=log.Model, Tokens=last!=null && last.total_tokens==value ? last : null });
                long old;
                log.Days.TryGetValue(date,out old);
                log.Days[date] = old + value;
            }
            catch (ArgumentException) { Partial = true; }
            catch (InvalidOperationException) { Partial = true; }
            catch (FormatException) { Partial = true; }
        }

        Log ReadFile(FileInfo file)
        {
            Log log;
            if (cache.TryGetValue(file.FullName,out log) && log.Size == file.Length && log.Modified == file.LastWriteTimeUtc) return log;
            if (log == null || file.Length <= log.Size) log = new Log();
            using (var stream = file.Open(FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete))
            {
                stream.Position = log.Offset;
                int n, count = 0;
                while ((n = stream.Read(buffer,0,buffer.Length)) > 0)
                {
                    for (int i = 0; i < n;)
                    {
                        int end = Array.IndexOf(buffer,(byte)10,i,n-i);
                        int size = (end < 0 ? n : end) - i;
                        if (count + size <= line.Length) Buffer.BlockCopy(buffer,i,line,count,size);
                        count += size;
                        if (end < 0) break;
                        if (count <= line.Length) ReadEvent(log,count);
                        i = end + 1;
                        log.Offset = stream.Position - n + i;
                        count = 0;
                    }
                }
                log.Size = stream.Position;
                log.Modified = file.LastWriteTimeUtc;
            }
            cache[file.FullName] = log;
            return log;
        }

        public Dictionary<DateTime,long> Load(string home)
        {
            current.Clear();
            Partial = false;
            Accounts = new Dictionary<string,Dictionary<DateTime,long>>();
            var days = new Dictionary<DateTime,long>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in new[] {"sessions","archived_sessions"})
            {
                var root = new DirectoryInfo(Path.Combine(home,folder));
                if (!root.Exists) continue;
                try
                {
                    foreach (var file in root.EnumerateFiles("rollout-*.jsonl",SearchOption.AllDirectories))
                    {
                        if (seen.Contains(file.Name)) continue;
                        try
                        {
                            var log = ReadFile(file);
                            current.Add(log);
                            seen.Add(file.Name);
                            Dictionary<DateTime,long> accountDays;
                            string key = log.Owner ?? "?";
                            if (!Accounts.TryGetValue(key,out accountDays)) Accounts[key] = accountDays = new Dictionary<DateTime,long>();
                            foreach (var pair in log.Days)
                            {
                                long old;
                                days.TryGetValue(pair.Key,out old);
                                days[pair.Key] = old + pair.Value;
                                accountDays.TryGetValue(pair.Key,out old);
                                accountDays[pair.Key] = old + pair.Value;
                            }
                        }
                        catch (IOException) { Partial = true; }
                        catch (UnauthorizedAccessException) { Partial = true; }
                    }
                }
                catch (IOException) { Partial = true; }
                catch (UnauthorizedAccessException) { Partial = true; }
            }
            return days;
        }
    }
}
