// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import Foundation

struct UsageThrottle: Error {
    let delay: TimeInterval
    init(_ header: String?) {
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.dateFormat = "EEE, dd MMM yyyy HH:mm:ss zzz"
        let value = header ?? ""
        delay = max(60, min(31536000, Double(value) ?? format.date(from: value)?.timeIntervalSinceNow ?? 120))
    }
}

struct AutoReading {
    let id: String
    let checked: Date
    let validUntil: Date
    let expiry: Date
    let free: Bool
    let exhausted: Bool
    let remaining: Double

    func fresh(_ now: Date) -> Bool { checked <= now && now < validUntil }

    init?(_ account: SavedAccount, _ data: UsageReport, now: Date = Date()) {
        let main = data.main
        guard !main.isEmpty, main.allSatisfy({ [18000, 604800].contains($0.seconds) && (0...100).contains($0.used) && ($0.reset == 0 || $0.reset > now.timeIntervalSince1970) }),
              let used = main.map(\.used).max() else { return nil }
        let empty = used == 100 && data.reached == true && data.allowed != true
        guard empty || (used < 100 && data.allowed == true && data.reached != true) else { return nil }
        var plan = data.plan?.lowercased() ?? ""
        if plan == "free" && account.business { plan = account.plan.lowercased() }
        guard empty || ["free", "plus", "go", "enterprise", "edu"].contains(plan) || plan.hasPrefix("pro") || SavedAccount.isBusiness(plan) else { return nil }
        id = account.id
        checked = now
        let next = main.map(\.reset).filter { $0 > 0 }.min() ?? .infinity
        validUntil = min(now.addingTimeInterval(330), Date(timeIntervalSince1970: next))
        free = plan == "free"
        let end = account.expires.flatMap(parseDate) ?? .distantFuture
        expiry = plan == "free" || (plan == "plus" && end <= now) ? .distantFuture : end
        exhausted = empty
        remaining = 100 - used
    }
}

struct AutoPolicy {
    var samples: [String: AutoReading] = [:]
    var due = Date.distantPast
    var throttled = Date.distantPast
    var initial = false
    var notified = false
    var generation = 0
    private var errors = 0
    private var attempts: [Date] = []

    mutating func reset(initial: Bool, now: Date = Date()) {
        generation += 1
        self.initial = initial
        errors = 0
        notified = false
        due = initial ? now : now.addingTimeInterval(60)
    }

    func ready(_ revision: Int, now: Date = Date()) -> Bool {
        generation == revision && now >= throttled && attempts.filter { now.timeIntervalSince($0) < 600 }.count < 2
    }

    mutating func restart(now: Date = Date()) {
        attempts = Array(attempts.suffix(1)) + [now]
        initial = false
        due = now.addingTimeInterval(60)
    }

    mutating func schedule(_ reading: AutoReading?, now: Date = Date()) {
        errors = reading == nil ? min(5, errors + 1) : 0
        var seconds = min(300, 15 << errors)
        if let value = reading {
            seconds = value.exhausted ? 60 : value.remaining <= 5 ? 12 : value.remaining <= 20 ? 30 : 60
        }
        due = now.addingTimeInterval(Double(seconds))
    }

    func ranked(_ ids: [String], current: String, now: Date = Date()) -> [AutoReading] {
        ids.compactMap { samples[$0] }.filter { $0.fresh(now) && !$0.exhausted && $0.expiry > now }.sorted {
            if $0.free != $1.free { return !$0.free }
            if $0.expiry != $1.expiry { return $0.expiry < $1.expiry }
            if $0.remaining != $1.remaining { return $0.remaining > $1.remaining }
            return $0.id == current && $1.id != current
        }
    }
}
