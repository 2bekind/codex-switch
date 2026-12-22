// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CodexSwitch
{
    sealed class ResetAnnouncement
    {
        public string Id, Kind;
        public DateTimeOffset At, Posted;
        public string Url { get { return "https://x.com/thsottiaux/status/" + Id; } }
        public string Key { get { return Id + ":" + At.ToUnixTimeSeconds() + ":" + Kind; } }

        public string Label(DateTimeOffset now, TimeZoneInfo zone)
        {
            var local = TimeZoneInfo.ConvertTime(At, zone);
            var today = TimeZoneInfo.ConvertTime(now, zone).Date;
            string day = local.Date == today ? Language.Text("Сегодня") : local.Date == today.AddDays(1) ?
                Language.Text("Завтра") : local.ToString("d MMM", Language.Culture);
            return day + " " + Language.Text(Kind) + " " + local.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        static object Get(Dictionary<string,object> map, string key)
        {
            object value;
            return map.TryGetValue(key, out value) ? value : null;
        }
        static bool Timestamp(string text, out DateTimeOffset value)
        {
            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out value)
                && Regex.IsMatch(text, @"(Z|[+-]\d\d:\d\d)$");
        }

        public static ResetAnnouncement Parse(string json, DateTimeOffset now)
        {
            var root = Identity.Map(Identity.Json.DeserializeObject(json));
            DateTimeOffset fetched;
            if (Identity.Text(Identity.Map(Get(root, "profile")), "handle") != "thsottiaux" ||
                Identity.Text(root, "source_scope") != "timeline" || !Equals(Get(root, "stale"), false) ||
                !Timestamp(Identity.Text(root, "fetched_at"), out fetched) || fetched < now.AddMinutes(-30) || fetched > now.AddMinutes(5))
                throw new FormatException();
            var tweets = Get(root, "tweets") as object[];
            if (tweets == null) throw new FormatException();
            var records = new List<ResetAnnouncement>();
            DateTimeOffset closed = DateTimeOffset.MinValue;
            foreach (var item in tweets.Concat(Get(root, "events") as object[] ?? new object[0]))
            {
                var post = Identity.Map(item);
                var id = Identity.Text(post, "id");
                bool entry = post.ContainsKey("summary");
                DateTimeOffset published;
                if (!Regex.IsMatch(id, @"^[0-9]{15,20}$") || Identity.Text(post, "url") != "https://x.com/thsottiaux/status/" + id ||
                    !Timestamp(Identity.Text(post, entry ? "announced_at" : "at"), out published) ||
                    published > now.AddMinutes(2) || published < now.AddDays(-3) ||
                    (entry && (Identity.Text(post, "type") != "reset" || Identity.Text(post, "scope") != "global"))) continue;
                string text = Identity.Text(post, entry ? "summary" : "text").ToLowerInvariant();
                if (text.Length > 4096 || !Regex.IsMatch(text, @"\bresets?\b") || Regex.IsMatch(text, @"\b(banked|individual|manual|credits?|maybe|might|could|if|hopefully|wish)\b|\?")) continue;
                if (Regex.IsMatch(text, @"\breset (?:has |is )?(?:landed|done|live|cancelled|canceled|delayed|postponed)\b|\b(?:we have|we've|just) reset (?:the )?(?:usage|limits)|\bno reset\b"))
                {
                    if (published > closed) closed = published;
                    continue;
                }
                var result = new ResetAnnouncement { Id = id, Posted = published };
                var window = Identity.Map(Get(post, "official_window"));
                var kind = Identity.Text(window, "target_kind");
                if (entry && Equals(Get(post,"preview"),true) && (kind == "deadline" || kind == "exact") &&
                    Timestamp(Identity.Text(window,"target_at"),out result.At))
                    result.Kind = kind == "deadline" ? "до" : "в";
                else if (!entry && !ReadTime(text, result)) continue;
                else if (entry) continue;
                if (result.At > published && result.At <= published.AddHours(50)) records.Add(result);
            }
            var newest = records.Where(x => x.Posted > closed).OrderByDescending(x => x.Posted).FirstOrDefault();
            return newest != null && newest.At > now ? newest : null;
        }

        static bool ReadTime(string text, ResetAnnouncement result)
        {
            const string reset = @"\breset(?:s)?\s+(?:(?:will |is |coming |lands? |landing |scheduled |happening |happen |be |go live |for |again |everyone |all |usage |limits? |codex ){0,6})";
            var relative = Regex.Match(text, reset + @"(in|within|over the next)\s+(?:(\d{1,3}|an?|one|the)\s+)(minutes?|mins?|hours?|hrs?)\b");
            if (relative.Success)
            {
                int n;
                if (!Int32.TryParse(relative.Groups[2].Value, out n)) n = 1;
                result.At = result.Posted.AddMinutes(n * (relative.Groups[3].Value.StartsWith("h") ? 60 : 1));
                result.Kind = relative.Groups[1].Value == "in" ? "около" : "до";
                return true;
            }
            var match = Regex.Match(text, reset + @"(?:(today|tomorrow)\s+)?(?:(at|by|around|before|about|~)\s*)?(\d{1,2})(?::([0-5]\d))?\s*(am|pm)?\s*(pst|pdt|pt|utc|gmt)\b(?:\s+(tomorrow|today))?");
            if (!match.Success) return false;
            var g = match.Groups;
            int hour = Int32.Parse(g[3].Value), minute = g[4].Success ? Int32.Parse(g[4].Value) : 0;
            if (hour > 23 || (g[5].Success && (hour > 12 || hour == 0)) || (!g[5].Success && !g[4].Success && hour <= 12)) return false;
            if (g[5].Success) hour = hour % 12 + (g[5].Value == "pm" ? 12 : 0);
            string zone = g[6].Value;
            var tz = zone == "pt" ? TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time") :
                zone == "pst" || zone == "pdt" ? TimeZoneInfo.CreateCustomTimeZone(zone, TimeSpan.FromHours(zone == "pst" ? -8 : -7), zone, zone) : TimeZoneInfo.Utc;
            var day = TimeZoneInfo.ConvertTime(result.Posted, tz).Date;
            if (g[1].Value == "tomorrow" || g[7].Value == "tomorrow" || Regex.IsMatch(text, @"\btomorrow,\s+we reset")) day = day.AddDays(1);
            var when = day.AddHours(hour).AddMinutes(minute);
            if (tz.IsInvalidTime(when) || tz.IsAmbiguousTime(when)) return false;
            result.At = TimeZoneInfo.ConvertTimeToUtc(when, tz);
            result.Kind = g[2].Value == "by" || g[2].Value == "before" ? "до" :
                g[2].Value == "at" || !g[2].Success ? "в" : "около";
            return true;
        }

        public static async Task<ResetAnnouncement> Fetch(CancellationToken token)
        {
            if (ServicePointManager.SecurityProtocol != (SecurityProtocolType)0 && (ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) == 0)
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate })
            using (var client = new HttpClient(handler))
            {
                stop.CancelAfter(12000);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("CodexSwitch/1.11");
                using (var response = await client.GetAsync("https://codex-reset.com/api/feed", HttpCompletionOption.ResponseHeadersRead, stop.Token).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    var bytes = await ProfileService.LimitedBytes(response, stop.Token).ConfigureAwait(false);
                    return Parse(Encoding.UTF8.GetString(bytes), DateTimeOffset.UtcNow);
                }
            }
        }
    }
}
