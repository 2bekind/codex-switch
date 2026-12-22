// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import Foundation

struct ResetAnnouncement: Equatable {
    let id: String
    let at: Date
    let kind: String
    var url: URL { URL(string: "https://x.com/thsottiaux/status/" + id)! }
    var key: String { "\(id):\(Int(at.timeIntervalSince1970)):\(kind)" }

    func hideKey(_ now: Date) -> String {
        "\(id):\(Int(Calendar.current.startOfDay(for: now).timeIntervalSince1970))"
    }

    func label(ru: Bool, now: Date, zone: TimeZone = .current) -> String {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = zone
        let date = DateFormatter()
        date.locale = Locale(identifier: ru ? "ru_RU" : "en_US_POSIX")
        date.timeZone = zone
        date.dateFormat = "d MMM"
        var day = date.string(from: at)
        if calendar.isDate(now, inSameDayAs: at) { day = ru ? "Сегодня" : "Today" }
        else if let next = calendar.date(byAdding: .day, value: 1, to: now), calendar.isDate(next, inSameDayAs: at) { day = ru ? "Завтра" : "Tomorrow" }
        date.dateFormat = "HH:mm"
        let word = ru ? (kind == "by" ? "до" : kind == "around" ? "около" : "в") : kind
        return "\(day) \(word) \(date.string(from: at))"
    }

    private static func time(_ text: String, posted: Date) -> (Date, String)? {
        let prefix = #"\breset(?:s)?\s+(?:(?:will |is |coming |lands? |landing |scheduled |happening |happen |be |go live |for |again |everyone |all |usage |limits? |codex ){0,6})"#
        func groups(_ pattern: String) -> [String]? {
            guard let regex = try? NSRegularExpression(pattern: prefix + pattern),
                  let match = regex.firstMatch(in: text, range: NSRange(text.startIndex..., in: text)) else { return nil }
            return (0..<match.numberOfRanges).map { i in
                guard let range = Range(match.range(at: i), in: text) else { return "" }
                return String(text[range])
            }
        }
        if let g = groups(#"(in|within|over the next)\s+(?:(\d{1,3}|an?|one|the)\s+)(minutes?|mins?|hours?|hrs?)\b"#) {
            let seconds = (Int(g[2]) ?? 1) * (g[3].hasPrefix("h") ? 3600 : 60)
            return (posted.addingTimeInterval(Double(seconds)), g[1] == "in" ? "around" : "by")
        }
        guard let g = groups(#"(?:(today|tomorrow)\s+)?(?:(at|by|around|before|about|~)\s*)?(\d{1,2})(?::([0-5]\d))?\s*(am|pm)?\s*(pst|pdt|pt|utc|gmt)\b(?:\s+(tomorrow|today))?"#), var hour = Int(g[3]), hour < 24 else { return nil }
        if !g[5].isEmpty {
            guard (1...12).contains(hour) else { return nil }
            hour = hour % 12 + (g[5] == "pm" ? 12 : 0)
        } else if g[4].isEmpty && hour <= 12 { return nil }
        let offset = g[6] == "pst" ? -8 : g[6] == "pdt" ? -7 : 0
        guard let zone = g[6] == "pt" ? TimeZone(identifier: "America/Los_Angeles") : TimeZone(secondsFromGMT: offset * 3600) else { return nil }
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = zone
        let tomorrow = g[1] == "tomorrow" || g[7] == "tomorrow" || text.range(of: #"\btomorrow,\s+we reset"#, options: .regularExpression) != nil
        guard let day = calendar.date(byAdding: .day, value: tomorrow ? 1 : 0, to: posted) else { return nil }
        var parts = calendar.dateComponents([.year, .month, .day], from: day)
        parts.hour = hour
        parts.minute = Int(g[4]) ?? 0
        guard let at = calendar.date(from: parts), calendar.component(.hour, from: at) == hour else { return nil }
        if [-3600.0, 3600.0].contains(where: { calendar.component(.hour, from: at.addingTimeInterval($0)) == hour }) { return nil }
        let kind = ["by", "before"].contains(g[2]) ? "by" : ["", "at"].contains(g[2]) ? "at" : "around"
        return (at, kind)
    }

    static func parse(_ data: Data, now: Date = Date()) throws -> ResetAnnouncement? {
        typealias Record = [String: Any]
        guard let root = try JSONSerialization.jsonObject(with: data) as? Record,
              (root["profile"] as? Record)?["handle"] as? String == "thsottiaux",
              root["source_scope"] as? String == "timeline", root["stale"] as? Bool == false,
              let fetched = parseDate(root["fetched_at"] as? String ?? ""),
              (-300...1800).contains(now.timeIntervalSince(fetched)),
              let tweets = root["tweets"] as? [Record] else { throw SwitchError.message("networkError") }
        var latest = Date.distantPast
        var result: ResetAnnouncement?
        for post in tweets + (root["events"] as? [Record] ?? []) {
            let event = post["summary"] != nil
            guard let id = post["id"] as? String, id.range(of: #"^[0-9]{15,20}$"#, options: .regularExpression) != nil,
                  post["url"] as? String == "https://x.com/thsottiaux/status/" + id,
                  let published = parseDate(post[event ? "announced_at" : "at"] as? String ?? ""),
                  published > latest, (-120...259200).contains(now.timeIntervalSince(published)),
                  let text = (post[event ? "summary" : "text"] as? String)?.lowercased(), text.count <= 4096,
                  text.range(of: #"\bresets?\b"#, options: .regularExpression) != nil,
                  text.range(of: #"\b(banked|individual|manual|credits?|maybe|might|could|if|hopefully|wish)\b|\?"#, options: .regularExpression) == nil else { continue }
            if event && (post["type"] as? String != "reset" || post["scope"] as? String != "global") { continue }
            if text.range(of: #"\breset (?:has |is )?(?:landed|done|live|cancelled|canceled|delayed|postponed)\b|\b(?:we have|we've|just) reset (?:the )?(?:usage|limits)|\bno reset\b"#, options: .regularExpression) != nil {
                latest = published
                result = nil
                continue
            }
            let target: (Date, String)
            if event {
                guard post["preview"] as? Bool == true, let window = post["official_window"] as? Record,
                      let kind = window["target_kind"] as? String, ["deadline", "exact"].contains(kind),
                      let at = parseDate(window["target_at"] as? String ?? "") else { continue }
                target = (at, kind == "deadline" ? "by" : "at")
            } else if let parsed = time(text, posted: published) { target = parsed }
            else { continue }
            guard target.0 > published, target.0.timeIntervalSince(published) <= 180000 else { continue }
            latest = published
            result = target.0 > now ? ResetAnnouncement(id: id, at: target.0, kind: target.1) : nil
        }
        return result
    }
}
