// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.Linq;

namespace CodexSwitch
{
    sealed class UsageThrottle : Exception
    {
        public readonly TimeSpan Delay;
        public UsageThrottle(TimeSpan delay) { Delay = TimeSpan.FromSeconds(Math.Max(60, Math.Min(delay.TotalSeconds, 31536000))); }
    }

    sealed class AutoReading
    {
        public string Id;
        public DateTimeOffset Checked, ValidUntil, Expiry;
        public bool Free, Exhausted;
        public double Remaining;
        public bool Fresh(DateTimeOffset now) { return now >= Checked && now < ValidUntil; }
        public static AutoReading Read(Account account, UsageSnapshot data, DateTimeOffset now)
        {
            if (data == null || data.Main == null || data.Main.Count == 0) return null;
            var windows = data.Main;
            if (windows.Any(w => (w.WindowSeconds != 18000 && w.WindowSeconds != 604800) || w.UsedPercent < 0 || w.UsedPercent > 100 ||
                (w.ResetAt > 0 && w.ResetAt <= now.ToUnixTimeSeconds()))) return null;
            var remaining = 100 - windows.Max(w => w.UsedPercent);
            bool exhausted = remaining == 0 && data.Reached == true && data.Allowed != true;
            if (!exhausted && (remaining <= 0 || data.Allowed != true || data.Reached == true)) return null;
            string plan = (data.Plan ?? "").ToLowerInvariant();
            if (plan == "free" && Account.IsBusiness(account.Plan)) plan = account.Plan.ToLowerInvariant();
            if (!exhausted && plan != "free" && plan != "plus" && !plan.StartsWith("pro") && !Account.IsBusiness(plan) && plan != "go" && plan != "enterprise" && plan != "edu") return null;
            DateTimeOffset end;
            if (plan == "free" || !DateTimeOffset.TryParse(account.SubscriptionUntil, out end) ||
                (plan == "plus" && end <= now)) end = DateTimeOffset.MaxValue;
            var until = now.AddSeconds(330);
            foreach (var w in windows) if (w.ResetAt > 0 && w.ResetAt < until.ToUnixTimeSeconds()) until = DateTimeOffset.FromUnixTimeSeconds(w.ResetAt);
            return new AutoReading { Id = account.Id, Checked = now, ValidUntil = until, Remaining = remaining, Exhausted = exhausted, Free = plan == "free", Expiry = end };
        }
    }

    sealed class AutoPolicy
    {
        public readonly Dictionary<string, AutoReading> Samples = new Dictionary<string, AutoReading>();
        public DateTimeOffset Due, Throttled;
        public bool Initial, Notified;
        public int Generation;
        int errors;
        readonly Queue<DateTimeOffset> attempts = new Queue<DateTimeOffset>();
        public void Reset(bool initial, DateTimeOffset now)
        {
            Generation++; Initial = initial; Notified = false; errors = 0;
            Due = initial ? now : now.AddSeconds(60);
        }
        public bool Ready(int generation, DateTimeOffset now)
        {
            while (attempts.Count > 0 && now - attempts.Peek() >= TimeSpan.FromMinutes(10)) attempts.Dequeue();
            return generation == Generation && now >= Throttled && attempts.Count < 2;
        }
        public void Restart(DateTimeOffset now)
        {
            attempts.Enqueue(now); Initial = false; Due = now.AddSeconds(60);
        }
        public void Schedule(AutoReading reading, DateTimeOffset now)
        {
            errors = reading == null ? Math.Min(errors + 1, 5) : 0;
            var seconds = reading == null ? Math.Min(300, 15 << errors) : reading.Exhausted ? 60 : reading.Remaining <= 5 ? 12 : reading.Remaining <= 20 ? 30 : 60;
            Due = now.AddSeconds(seconds);
        }
        public IEnumerable<AutoReading> Ranked(IEnumerable<string> ids, string current, DateTimeOffset now)
        {
            return ids.Where(Samples.ContainsKey).Select(id => Samples[id])
                .Where(x => x != null && x.Fresh(now) && !x.Exhausted && x.Expiry > now)
                .OrderBy(x => x.Free).ThenBy(x => x.Expiry).ThenByDescending(x => x.Remaining).ThenByDescending(x => x.Id == current);
        }
    }
}
