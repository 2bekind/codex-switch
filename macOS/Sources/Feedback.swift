// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import SwiftUI

struct FeedbackForm: Decodable, Identifiable {
    let Id, Title, Body, Prompt, Submit: String
    let Stars, Text, Git, RequireStars, RequireText, Required: Bool
    var id: String { Id }
}

@MainActor final class Feedback: ObservableObject {
    @Published var form: FeedbackForm?
    @Published var asking = false
    @Published var failed = false
    @Published var sending = false
    private let prefs = UserDefaults.standard
    private var polling = false
    private var client = ""
    private var launched = false
    private var dirty = false
    private func identifier() -> String { UUID().uuidString.lowercased().replacingOccurrences(of: "-", with: "") }
    func count(_ name: String) {
        #if !DIAGNOSTICS
        guard prefs.bool(forKey:"ShareUsage") else { return }
        var counts = prefs.dictionary(forKey:"UsageTotals") as? [String:Int] ?? [:]
        counts[name,default:0] += 1
        prefs.set(counts,forKey:"UsageTotals")
        dirty = true
        #endif
    }
    private func request(_ path: String, _ body: [String:Any]? = nil) async throws -> Data {
        var req = URLRequest(url:URL(string:"https://switch-feedback.toterkabluki.workers.dev/"+path)!,cachePolicy:.reloadIgnoringLocalCacheData,timeoutInterval:10)
        if let body = body {
            req.httpMethod = "POST"
            req.setValue("application/json",forHTTPHeaderField:"Content-Type")
            req.httpBody = try JSONSerialization.data(withJSONObject:body)
        }
        let (data,response) = try await URLSession.shared.data(for:req)
        guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw URLError(.badServerResponse) }
        return data
    }
    func poll(_ ready: () -> Bool) async {
        #if !DIAGNOSTICS
        guard !polling, !sending, !asking, NSApp.isActive, ready() else { return }
        polling = true
        defer { polling = false }
        if prefs.bool(forKey:"ShareUsage") {
            if !launched { launched = true; count("Launch") }
            if dirty {
                let key = prefs.string(forKey:"UsageID") ?? identifier()
                prefs.set(key,forKey:"UsageID")
                dirty = false
                if (try? await request("usage",["Client":key,"Counts":prefs.dictionary(forKey:"UsageTotals") ?? [:]])) == nil { dirty = true }
            }
        }
        guard let data = try? await request("current"), ready(), NSApp.isActive, !sending, !asking else { return }
        guard let f = try? JSONDecoder().decode(FeedbackForm.self,from:data) else { form = nil; return }
        guard form?.Id != f.Id, prefs.string(forKey:"LastAnswer") != f.Id else { return }
        if prefs.string(forKey:"SeenForm") != f.Id {
            prefs.set(f.Id,forKey:"SeenForm")
            prefs.set(identifier(),forKey:"AnswerID")
        }
        client = prefs.string(forKey:"AnswerID") ?? identifier()
        failed = false
        form = f
        _ = try? await request("answer",["Client":client,"Id":f.Id,"Kind":"shown"])
        #endif
    }
    func close(link: Bool = false) {
        guard let f = form, !sending, asking || !f.Required || failed else { return }
        let event = asking ? "link" : "closed"
        let report = !asking || link
        prefs.set(f.Id,forKey:"LastAnswer")
        form = nil
        asking = false
        if report { Task { [client] in _ = try? await request("answer",["Client":client,"Id":f.Id,"Kind":event]) } }
    }
    func send(_ score: Int,_ message: String,_ root: URL) async {
        guard let f = form,!sending else { return }
        sending = true
        defer { sending = false }
        let date = try? root.resourceValues(forKeys:[.creationDateKey]).creationDate
        let fmt = DateFormatter()
        fmt.locale = Locale(identifier:"en_US_POSIX")
        fmt.dateFormat = "yyyy-MM-dd"
        do {
            _ = try await request("answer",["Client":client,"Id":f.Id,"Kind":"sent","Stars":score,"Message":message,"Since":date.map { fmt.string(from:$0) } ?? ""])
            prefs.set(f.Id,forKey:"LastAnswer")
            if score >= 4 && f.Git { asking = true } else { form = nil }
        } catch { failed = true }
    }
}

struct FeedbackSheet: View {
    @ObservedObject var state: Feedback
    let f: FeedbackForm
    let root: URL
    let ru, light: Bool
    @State private var score = 0
    @State private var message = ""
    @Environment(\.accessibilityReduceMotion) var reduced
    private var clean: String { message.trimmingCharacters(in:.whitespacesAndNewlines) }
    private var valid: Bool {
        (!f.Stars || !f.RequireStars || score > 0) && (!f.Text || !f.RequireText || !clean.isEmpty) &&
        ((!f.Stars && !f.Text) || score > 0 || !clean.isEmpty) && message.utf16.count <= 600
    }
    private func action(_ label: String,_ primary: Bool,_ run: @escaping () -> Void) -> some View {
        Button(action:run) {
            Text(label).fontWeight(.semibold).frame(maxWidth:.infinity).frame(height:38)
                .foregroundStyle(primary ? (light ? Color.white : Color.black) : Color.secondary)
                .background(primary ? (light ? Color.black : Color.white) : Color.clear,in:Capsule())
        }.buttonStyle(PressStyle())
    }
    var body: some View {
        ZStack {
            Color.black.opacity(0.45).contentShape(Rectangle()).onTapGesture { state.close() }
            VStack(alignment:.leading,spacing:16) {
                HStack {
                    Text(verbatim:state.asking ? (ru ? "Поставите звезду на GitHub?" : "Star Codex Switch on GitHub?") : f.Title).font(.system(size:22,weight:.bold)).fixedSize(horizontal:false,vertical:true)
                    Spacer()
                    if !f.Required || state.failed || state.asking {
                        Button { state.close() } label: { CoolGlyph("Close").frame(width:18,height:18).foregroundStyle(.secondary) }.buttonStyle(PressStyle())
                    }
                }
                if state.asking {
                    HStack {
                        action(ru ? "Нет, спасибо" : "No, thanks",false) { state.close() }
                        action(ru ? "Да, хочу!" : "Yes, please!",true) {
                            state.close(link:NSWorkspace.shared.open(URL(string:"https://github.com/2bekind/codex-switch")!))
                        }
                    }
                } else {
                    if !f.Body.isEmpty { Text(verbatim:f.Body).foregroundStyle(.secondary).fixedSize(horizontal:false,vertical:true) }
                    if f.Stars {
                        HStack(spacing:10) {
                            ForEach(1...5,id:\.self) { n in
                                Button { withAnimation(reduced ? nil : .spring(response:0.23,dampingFraction:0.65)) { score = score == n ? 0 : n } } label: {
                                    Image(systemName:n <= score ? "star.fill" : "star").font(.system(size:26,weight:.medium,design:.rounded)).foregroundColor(n <= score ? .yellow : .secondary).scaleEffect(n == score ? 1.12 : 1).frame(width:42,height:44)
                                }.buttonStyle(PressStyle()).accessibilityLabel("\(n) / 5")
                            }
                        }.frame(maxWidth:.infinity)
                    }
                    if f.Text {
                        VStack(alignment:.leading,spacing:6) {
                            Text(verbatim:f.Prompt + (f.RequireText ? " *" : "")).foregroundStyle(.secondary)
                            TextEditor(text:$message).scrollContentBackground(.hidden).frame(height:80).padding(10).background(Color.primary.opacity(0.06),in:RoundedRectangle(cornerRadius:14))
                            if message.utf16.count > 550 { Text("\(message.utf16.count) / 600") }
                        }
                    }
                    if state.failed { Text(ru ? "Не удалось отправить" : "Couldn’t send feedback").foregroundStyle(.secondary) }
                    action(state.sending ? "…" : f.Submit,true) { Task { await state.send(score,clean,root) } }.disabled(!valid).opacity(valid ? 1 : 0.45)
                }
            }.disabled(state.sending).padding(24).frame(width:452).background(light ? Color.white : Color(white:0.065),in:RoundedRectangle(cornerRadius:25)).contentShape(Rectangle()).onTapGesture {}.animation(reduced ? nil : .easeInOut(duration:0.2),value:state.asking)
        }
    }
}
