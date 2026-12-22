// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import SwiftUI
import CryptoKit
import Foundation

struct ActivityValue {
    var tokens = 0
    var dollars = 0.0
    var partial = false
    mutating func add(_ value: ActivityValue) {
        tokens += value.tokens
        dollars += value.dollars
        partial = partial || value.partial
    }
}

struct ActivityReport {
    var groups: [String: [Date: ActivityValue]] = [:]
    var prices = [
        "gpt-6.3-astra": [8.0,0.4,10,40,272000,16,0.8,20,60],
        "gpt-6.2-sol": [2,0.1,2.5,10,272000,4,0.2,5,15],
        "gpt-6.1-sol": [2,0.1,2.5,10,272000,4,0.2,5,15],
        "gpt-6.1-terra": [1,0.05,1.25,5,272000,2,0.1,2.5,7.5],
        "gpt-6-luna": [0.1,0.01,0.125,0.5,272000,0.2,0.02,0.25,0.75]
    ]
    var fx: [String:Double] = ["USD":1]
    var incomplete = false
    static let currencies = ["USD","RUB","EUR","GBP","CNY","JPY","CHF","CAD","AUD"]

    static func fetch(_ url: String, key: String) async -> Data? {
        let defaults = UserDefaults.standard
        let date = defaults.object(forKey: key + ".date") as? Date ?? .distantPast
        if Date().timeIntervalSince(date) < 21600 { return nil }
        var request = URLRequest(url: URL(string: url)!)
        request.timeoutInterval = 12
        guard let (data,response) = try? await URLSession.shared.data(for: request),
              (response as? HTTPURLResponse)?.statusCode == 200 else { return nil }
        return data
    }

    mutating func rates() async {
        let defaults = UserDefaults.standard
        if let stored = defaults.dictionary(forKey: "activityPrices") as? [String:[Double]] {
            for (key,row) in stored where row.count == 4 || row.count == 9 { prices[key] = row }
        }
        if let stored = defaults.dictionary(forKey: "activityFX") as? [String:Double] { fx.merge(stored) { _,new in new } }
        async let table = Self.fetch("https://models.dev/api.json", key: "activityPrices")
        async let exchange = Self.fetch("https://www.cbr.ru/scripts/XML_daily.asp", key: "activityFX")
        if let data = await table, let root = try? JSONSerialization.jsonObject(with: data) as? [String:Any],
           let provider = root["openai"] as? [String:Any], let models = provider["models"] as? [String:[String:Any]] {
            func row(_ fields: [String:Any]) -> [Double]? {
                guard let input = fields["input"] as? Double, let output = fields["output"] as? Double, input > 0, output > 0 else { return nil }
                return [input,fields["cache_read"] as? Double ?? -1,fields["cache_write"] as? Double ?? -1,output]
            }
            for (name,model) in models {
                guard let cost = model["cost"] as? [String:Any], var values = row(cost) else { continue }
                for tier in cost["tiers"] as? [[String:Any]] ?? [] {
                    if let meta = tier["tier"] as? [String:Any], meta["type"] as? String == "context",
                       let limit = meta["size"] as? Double, let long = row(tier) {
                        values += [limit] + long
                        break
                    }
                }
                prices[name] = values
            }
            defaults.set(prices,forKey:"activityPrices")
            defaults.set(Date(),forKey:"activityPrices.date")
        }
        if let data = await exchange, let xml = try? XMLDocument(data:data,options:[.nodeLoadExternalEntitiesNever]) {
            var values: [String:Double] = ["RUB":1]
            for node in xml.rootElement()?.elements(forName:"Valute") ?? [] {
                func field(_ name:String) -> String { node.elements(forName:name).first?.stringValue ?? "" }
                let code = field("CharCode")
                if Self.currencies.contains(code), let price = Double(field("Value").replacingOccurrences(of:",",with:".")),
                   let units = Double(field("Nominal")), price > 0, units > 0 { values[code] = price / units }
            }
            if let usd = values["USD"] {
                fx = values.mapValues { usd / $0 }
                defaults.set(fx,forKey:"activityFX")
                defaults.set(Date(),forKey:"activityFX.date")
            }
        }
    }

    func cost(_ model:String, _ usage:[String:Int]) -> Double? {
        guard let p = prices[model], let input = usage["input_tokens"], let output = usage["output_tokens"] else { return nil }
        let cached = usage["cached_input_tokens"] ?? 0
        let write = usage["cache_write_input_tokens"] ?? 0
        let i = p.count == 9 && Double(input) > p[4] ? 5 : 0
        guard input >= cached + write, cached == 0 || p[i+1] >= 0, write == 0 || p[i+2] >= 0 else { return nil }
        let prompt = Double(input-cached-write)*p[i] + Double(cached)*p[i+1]
        return (prompt + Double(write)*p[i+2] + Double(output)*p[i+3]) / 1e6
    }

    mutating func scan() {
        let fm = FileManager.default
        let home = ProcessInfo.processInfo.environment["CODEX_HOME"].map { URL(fileURLWithPath:$0) } ?? fm.homeDirectoryForCurrentUser.appendingPathComponent(".codex")
        let format = ISO8601DateFormatter()
        format.formatOptions = [.withInternetDateTime,.withFractionalSeconds]
        let plain = ISO8601DateFormatter()
        var seen = Set<String>()
        for dir in ["sessions","archived_sessions"] {
            guard let files = fm.enumerator(at:home.appendingPathComponent(dir),includingPropertiesForKeys:nil,options:[.skipsHiddenFiles]) else { continue }
            for case let file as URL in files where file.pathExtension == "jsonl" && file.lastPathComponent.hasPrefix("rollout-") {
                if Task.isCancelled { return }
                guard seen.insert(file.lastPathComponent).inserted else { continue }
                guard let stream = fopen(file.path,"r") else { incomplete = true; continue }
                var buffer: UnsafeMutablePointer<CChar>?
                var size = 0
                defer { free(buffer); fclose(stream) }
                var owner = "?", model = "", previous = 0
                while true {
                    let count = getline(&buffer,&size,stream)
                    guard count >= 0, let bytes = buffer else { break }
                    if count > 524288 { continue }
                    let header = String(decoding:UnsafeRawBufferPointer(start:bytes,count:min(count,220)),as:UTF8.self)
                    guard header.contains("\"token_count\"") || header.contains("\"turn_context\"") || header.contains("\"session_meta\""),
                          let event = try? JSONSerialization.jsonObject(with:Data(bytes:bytes,count:count)) as? [String:Any],
                          let payload = event["payload"] as? [String:Any] else { continue }
                    if event["type"] as? String == "session_meta", let account = payload["creator_account_id"] as? String, let user = payload["creator_user_id"] as? String {
                        owner = SHA256.hash(data:Data((account+"\n"+user).utf8)).map { String(format:"%02x",$0) }.joined()
                    }
                    if event["type"] as? String == "turn_context" { model = payload["model"] as? String ?? "" }
                    guard payload["type"] as? String == "token_count", let info = payload["info"] as? [String:Any],
                          let total = info["total_token_usage"] as? [String:Any], let n = total["total_tokens"] as? Int,
                          let stamp = event["timestamp"] as? String, let instant = format.date(from:stamp) ?? plain.date(from:stamp) else { continue }
                    let last = info["last_token_usage"] as? [String:Int] ?? [:]
                    let amount = previous == 0 || n < previous ? last["total_tokens"] ?? n : n-previous
                    previous = n
                    guard amount > 0 else { continue }
                    let day = Calendar.current.startOfDay(for:instant)
                    let usd = amount == last["total_tokens"] ? cost(model,last) : nil
                    let value = ActivityValue(tokens:amount,dollars:usd ?? 0,partial:usd == nil)
                    for key in ["",owner] { groups[key,default:[:]][day,default:ActivityValue()].add(value) }
                }
            }
        }
    }
}
