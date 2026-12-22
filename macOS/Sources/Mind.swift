// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import SwiftUI
import WebKit
import CryptoKit

private struct MindCache: Codable {
    struct Row: Codable {
        let text, date, kind: String
        let n: Int
        var project:String? = nil
        var chat:String? = nil
        var identity:String? = nil
    }
    var stamp = ""
    var project = ""
    var owner = "?"
    var chat = ""
    var offset: Int64 = 0
    var rows = [Row]()
}

private final class MindIndex {
    static let queue = DispatchQueue(label:"Mind.Index",qos:.utility)
    static func key(_ name:String,_ scope:String) -> String {
        SHA256.hash(data:Data((name+"\n"+scope).utf8)).map { String(format:"%02x",$0) }.joined()
    }
    let home: URL
    let folder: URL
    var first = true
    var stamps = [String:String]()
    let format = ISO8601DateFormatter()
    let secret = try! NSRegularExpression(pattern:#"(?i)(?:api[_ -]?key|secret|password|passwd|парол|токен|token|authorization|cookie|bearer|private key|ключ|access[_ -]?key|credentials?|(?:sk|ghp|github_pat|xox[baprs])[-_]|[a-z0-9_+/=-]{32,}|://\S+[:?@]\S+|[\w.+-]{1,64}@[\w.-]+\.\w+)"#)
    init() {
        let fm = FileManager.default
        let base = ProcessInfo.processInfo.environment["CODEX_HOME"].map { URL(fileURLWithPath:$0) } ?? fm.homeDirectoryForCurrentUser.appendingPathComponent(".codex")
        home = base
        folder = fm.urls(for:.applicationSupportDirectory,in:.userDomainMask)[0].appendingPathComponent("Codex Switch/Mind/"+Self.key(base.path,"mind3"))
    }
    var edits: URL { folder.appendingPathComponent("changes.json") }
    func clean(_ raw:String) -> String {
        raw.replacingOccurrences(of:#"(?is)-----BEGIN[^-]*PRIVATE KEY-----.*?(?:-----END[^-]*PRIVATE KEY-----|$)"#,with:"…",options:.regularExpression).components(separatedBy:"\n").map { line in
            secret.firstMatch(in:line,range:NSRange(line.startIndex...,in:line)) == nil ? line : "…"
        }.joined(separator:"\n").trimmingCharacters(in:.whitespacesAndNewlines)
    }
    func read(_ file:URL,_ source:Int,_ id:String,_ stamp:String,_ length:Int64,_ cancelled:()->Bool) throws -> MindCache {
        let path = folder.appendingPathComponent(id)
        var cache = (try? JSONDecoder().decode(MindCache.self,from:Data(contentsOf:path))) ?? MindCache()
        if cache.stamp == stamp { return cache }
        if source == 2 {
            cache = MindCache()
            cache.project = "Codex"
            let date = try file.resourceValues(forKeys:[.creationDateKey]).creationDate ?? Date()
            let text = try String(contentsOf:file,encoding:.utf8)
            var project = "", group = ""
            var seen = Set<String>()
            for part in text.replacingOccurrences(of:#"(?m)^(?=#{1,2} )"#,with:"\u{001f}",options:.regularExpression).components(separatedBy:"\u{001f}") {
                func field(_ pattern:String) -> String {
                    guard let regex = try? NSRegularExpression(pattern:pattern),let match = regex.firstMatch(in:part,range:NSRange(part.startIndex...,in:part)),let r = Range(match.range(at:1),in:part) else { return "" }
                    return String(part[r])
                }
                if part.hasPrefix("# Task Group:") { group = clean(field(#"^# Task Group:([^\n]+)"#));project = "" }
                let cwd = field(#"cwd=(.+?)(?:, rollout_path=|, updated_at=|\r?\n)"#)
                if !cwd.isEmpty { project = clean(cwd) }
                let chat = UUID(uuidString:field(#"thread_id=([0-9a-fA-F-]{36})"#))?.uuidString.lowercased() ?? ""
                let instant = format.date(from:field(#"updated_at=([0-9T:+.Z-]+)"#)) ?? date
                let value = clean(part.replacingOccurrences(of:#"(?m)^(?:### (?:rollout_summary_files|keywords)|- rollout_summaries/.*|scope:.*|applies_to:.*)\r?$"#,with:"",options:.regularExpression)).trimmingCharacters(in:CharacterSet(charactersIn:"# ")).replacingOccurrences(of:#"\n{3,}"#,with:"\n\n",options:.regularExpression)
                if value.count<3 || value.hasPrefix("Task Group:") { continue }
                var identity = Self.key(group+chat,value.components(separatedBy:"\n")[0])
                if !seen.insert(identity).inserted { identity = Self.key(identity,value) }
                cache.rows.append(.init(text:value,date:format.string(from:instant),kind:"memory",n:cache.rows.count,project:project,chat:chat,identity:identity))
            }
        } else {
            if file.pathExtension=="zst" || cache.offset<=0 || length<=cache.offset { cache = MindCache() }
            let start = cache.offset
            try MindStream.lines(file,start,cancelled) { data,position in
                cache.offset = position
                let head = String(decoding:data.prefix(320),as:UTF8.self)
                guard head.contains("\"session_meta\"") || (head.contains("\"response_item\"") && head.contains("\"message\"")),
                      let event = try? JSONSerialization.jsonObject(with:data) as? [String:Any],
                      let p = event["payload"] as? [String:Any] else { return }
                if event["type"] as? String == "session_meta" {
                    cache.project = clean(p["cwd"] as? String ?? "")
                    if let id = p["id"] as? String,UUID(uuidString:id) != nil { cache.chat = id }
                    if let a = p["creator_account_id"] as? String,let u = p["creator_user_id"] as? String { cache.owner = Self.key(a,u) }
                    return
                }
                guard event["type"] as? String == "response_item",p["type"] as? String == "message",
                      let role = p["role"] as? String,role=="user" || role=="assistant",
                      let parts = p["content"] as? [[String:Any]],let date = event["timestamp"] as? String else { return }
                let raw = parts.filter { ["input_text","output_text"].contains($0["type"] as? String ?? "") }.compactMap { $0["text"] as? String }.joined(separator:"\n").trimmingCharacters(in:.whitespacesAndNewlines)
                if ["# AGENTS.md","<environment_context>","<turn_aborted>","<permissions instructions>","<subagent_notification>","<INSTRUCTIONS>","<skill>"].contains(where:{raw.hasPrefix($0)}) { return }
                let value = clean(raw)
                if !value.trimmingCharacters(in:CharacterSet.whitespacesAndNewlines.union(CharacterSet(charactersIn:"…"))).isEmpty {
                    cache.rows.append(.init(text:value,date:date,kind:role,n:cache.rows.count))
                }
            }
        }
        cache.stamp = stamp
        try JSONEncoder().encode(cache).write(to:path,options:.atomic)
        return cache
    }
    func scan(_ mask:Int,_ cancelled:()->Bool,_ send:([String:Any])->Void) throws {
        let fm = FileManager.default
        var files = [String:(URL,Int)]()
        for (i,name) in ["sessions","archived_sessions","memories"].enumerated() where mask & (1<<i) == 0 {
            guard let entries = fm.enumerator(at:home.appendingPathComponent(name),includingPropertiesForKeys:nil,options:.skipsHiddenFiles) else { continue }
            for case let file as URL in entries {
                let f = file.lastPathComponent
                if i==2 {
                    guard f=="MEMORY.md" || (file.path.contains("/ad_hoc/") && f.hasSuffix(".md")) else { continue }
                } else if !f.hasPrefix("rollout-") || (!f.hasSuffix(".jsonl") && !f.hasSuffix(".jsonl.zst")) { continue }
                let id = Self.key(f.replacingOccurrences(of:".jsonl.zst",with:".jsonl"),"source")+".idx"
                if files[id]==nil || (files[id]?.0.pathExtension=="zst" && file.pathExtension=="jsonl") { files[id] = (file,i) }
            }
        }
        var changed = first
        first = false
        var errors = 0
        for id in try fm.contentsOfDirectory(atPath:folder.path) where id.hasSuffix(".idx") && files[id]==nil {
            try fm.removeItem(at:folder.appendingPathComponent(id))
            stamps[id] = nil
            changed = true
        }
        for (i,pair) in files.enumerated() {
            if cancelled() { return }
            let (id,(file,source)) = pair
            do {
                let meta = try file.resourceValues(forKeys:[.fileSizeKey,.contentModificationDateKey])
                let date = meta.contentModificationDate ?? Date()
                let length = Int64(meta.fileSize ?? 0)
                let stamp = "\(length)-\(date.timeIntervalSince1970)-\(source)"
                if stamps[id]==stamp { continue }
                let cache = try read(file,source,id,stamp,length,cancelled)
                let object = try JSONSerialization.jsonObject(with:JSONEncoder().encode(cache))
                send(["key":id,"source":source,"modified":format.string(from:date),"done":i+1,"total":files.count,"cache":object])
                stamps[id] = stamp
                changed = true
            } catch { errors += 1 }
        }
        if changed || errors>0 { send(["keys":Array(files.keys),"errors":errors]) }
    }
}

struct MindView: NSViewRepresentable {
    let ru,light: Bool
    let accounts:[SavedAccount]
    @Binding var expanded:Bool
    let close:()->Void

    final class Bridge:NSObject,WKScriptMessageHandler,WKNavigationDelegate {
        var parent:MindView
        var lastExpanded = false
        weak var web:WKWebView?
        private let index = MindIndex()
        private var work:DispatchWorkItem?
        init(_ value:MindView) { parent = value }
        func send(_ value:[String:Any]) {
            DispatchQueue.main.async { [weak self] in
                self?.web?.callAsyncJavaScript("window.receive(payload)",arguments:["payload":value],in:nil,in:.page,completionHandler:nil)
            }
        }
        func webView(_ webView:WKWebView,didFinish navigation:WKNavigation!) {
            if let window = webView.window, window.isKeyWindow { window.makeFirstResponder(webView) }
            let accounts = Dictionary(parent.accounts.map { ($0.id,$0.name) },uniquingKeysWith:{a,_ in a})
            let ru = parent.ru,light = parent.light
            MindIndex.queue.async { [weak self] in
                guard let self else { return }
                do {
                    try FileManager.default.createDirectory(at:self.index.folder,withIntermediateDirectories:true,attributes:[.posixPermissions:0o700])
                    let edits = (try? JSONSerialization.jsonObject(with:Data(contentsOf:self.index.edits))) ?? [String:Any]()
                    guard let surface = Bundle.main.url(forResource:"Mind",withExtension:"bin"),
                          let notice = Bundle.main.url(forResource:"MindAtlas",withExtension:"txt") else {
                        self.send(["failed":true])
                        return
                    }
                    self.send(["init":true,"ru":ru,"light":light,"accounts":accounts,"edits":edits,
                               "anatomyData":try Data(contentsOf:surface).base64EncodedString(),
                               "atlasNotice":try String(contentsOf:notice,encoding:.utf8)])
                } catch { self.send(["failed":true]) }
            }
        }
        func webView(_ webView:WKWebView,decidePolicyFor action:WKNavigationAction,decisionHandler:@escaping(WKNavigationActionPolicy)->Void) {
            decisionHandler(action.request.url?.absoluteString=="about:blank" ? .allow : .cancel)
        }
        func stop() { work?.cancel();work = nil }
        func scan(_ mask:Int) {
            stop()
            let flag = Progress(totalUnitCount:1)
            let item = DispatchWorkItem { [weak self] in
                guard let self else { return }
                do {
                    try self.index.scan(mask,{flag.isCancelled},self.send)
                } catch { self.send(["failed":true]) }
                DispatchQueue.main.asyncAfter(deadline:.now()+15) { [weak self] in
                    if !flag.isCancelled { self?.scan(mask) }
                }
            }
            work = item
            cancellation?.cancel()
            cancellation = flag
            MindIndex.queue.async(execute:item)
        }
        var cancellation:Progress?
        func userContentController(_ controller:WKUserContentController,didReceive message:WKScriptMessage) {
            guard message.frameInfo.isMainFrame,let s = message.body as? String else { return }
            if s=="full" || s=="small" { parent.expanded = s=="full" }
            else if s=="close" { parent.close() }
            else if s.hasPrefix("scan:"),let mask = Int(s.dropFirst(5)),(0...7).contains(mask) { scan(mask) }
            else if s.hasPrefix("save:") {
                let file = index.edits
                MindIndex.queue.async { [weak self] in
                    do { try Data(s.dropFirst(5).utf8).write(to:file,options:.atomic) }
                    catch { self?.send(["saveFailed":true]) }
                }
            }
            else if s.hasPrefix("chat:"),let id = UUID(uuidString:String(s.dropFirst(5))),let url = URL(string:"codex://threads/"+id.uuidString.lowercased()) {
                if !NSWorkspace.shared.open(url) { send(["chatFailed":true]) }
            }
        }
    }
    func makeCoordinator() -> Bridge { Bridge(self) }
    func makeNSView(context:Context) -> WKWebView {
        let config = WKWebViewConfiguration()
        config.websiteDataStore = .nonPersistent()
        config.userContentController.add(context.coordinator,name:"mind")
        let view = WKWebView(frame:.zero,configuration:config)
        view.navigationDelegate = context.coordinator
        context.coordinator.web = view
        if let file = Bundle.main.url(forResource:"Mind",withExtension:"html"),let html = try? String(contentsOf:file,encoding:.utf8) {
            view.loadHTMLString(html,baseURL:nil)
        }
        return view
    }
    func updateNSView(_ view:WKWebView,context:Context) {
        let bridge = context.coordinator
        bridge.parent = self
        if bridge.lastExpanded != expanded {
            bridge.lastExpanded = expanded
            bridge.send(["expanded":expanded])
        }
    }
    static func dismantleNSView(_ view:WKWebView,coordinator:Bridge) {
        coordinator.cancellation?.cancel()
        coordinator.stop()
        coordinator.web = nil
        view.configuration.userContentController.removeScriptMessageHandler(forName:"mind")
        view.stopLoading()
        view.loadHTMLString("",baseURL:nil)
    }
}
