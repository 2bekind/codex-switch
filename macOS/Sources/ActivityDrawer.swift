// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import AppKit
import SwiftUI

private struct DrawerDragArea: NSViewRepresentable {
    final class DragView: NSView {
        override func mouseDown(with event: NSEvent) {
            window?.performDrag(with: event)
        }
    }

    func makeNSView(context: Context) -> DragView { DragView(frame: .zero) }
    func updateNSView(_ nsView: DragView, context: Context) {}
}

struct ActivityDrawer: View {
    let accounts: [SavedAccount]
    let ru: Bool
    let light: Bool
    @Environment(\.accessibilityReduceMotion) var reduced
    @AppStorage("activityTourDone") private var done = false
    @AppStorage("activityCurrency") private var currency = "USD"
    @State private var report = ActivityReport()
    @State private var mode = 0
    @State private var selected = ""
    @State private var menu = 0
    @State private var mind = false
    @State private var expanded = false
    private var section:String { ru ? "Активность токенов" : "Token activity" }
    private var sheetHeight:CGFloat {
        guard open && mind else { return 332 }
        return min(710, max(332, (expanded ? 710 : 332) + drag))
    }
    private var sheetOffset:CGFloat {
        if open && mind && expanded { return 0 }
        return min(0, max(26-sheetHeight, (open ? 0 : 26-sheetHeight)+drag))
    }
    @State private var year = Calendar.current.component(.year,from:Date())
    @State private var open = false
    @State private var loading = false
    @GestureState private var drag: CGFloat = 0
    @Namespace private var motion
    private var bg: Color { light ? Color(white:0.93) : Color(white:0.08) }
    private var fg: Color { light ? .black : .white }
    private var animation: Animation? { reduced ? nil : .easeInOut(duration:0.23) }
    private var tour: Bool { !done && !CommandLine.arguments.contains("--ui-smoke") }
    private var ids: [String] {
        let saved = accounts.map(\.id)
        return [""] + saved + report.groups.keys.filter { !$0.isEmpty && !saved.contains($0) }.sorted()
    }
    private func name(_ id:String) -> String {
        if id.isEmpty { return ru ? "Все аккаунты" : "All accounts" }
        if id == "?" { return ru ? "Без привязки" : "Unassigned" }
        if let account = accounts.first(where: { $0.id == id }) { return account.name }
        return (ru ? "Архив " : "Archive ") + String(max(1,(ids.firstIndex(of:id) ?? 0)-accounts.count))
    }
    private var days: [Date:ActivityValue] {
        (report.groups[selected] ?? [:]).filter { Calendar.current.component(.year,from:$0.key) == year }
    }
    private var earliest: Int {
        Calendar.current.component(.year,from:report.groups[selected]?.keys.min() ?? Date())
    }
    private var total: ActivityValue { days.values.reduce(into:ActivityValue()) { $0.add($1) } }
    private func price(_ value:ActivityValue) -> String {
        if value.partial && value.dollars == 0 { return ru ? "Нет цены" : "Unpriced" }
        let code = report.fx[currency] == nil ? "USD" : currency
        let amount = value.dollars * (report.fx[code] ?? 1)
        return "API " + (value.partial ? "≥ " : "≈ ") + amount.formatted(.currency(code:code).precision(.fractionLength(amount > 0 && amount < 0.01 ? 5 : 2)))
    }
    private func toggle(_ show:Bool) {
        withAnimation(animation) {
            menu = 0
            open = show
            if !show { done = true; mind = false; expanded = false }
        }
    }
    private var grip: some View {
        Capsule().fill(fg.opacity(tour ? 0.95 : 0.5)).frame(width:54,height:5)
            .frame(width:110,height:26).contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance:0,coordinateSpace:.global)
                .updating($drag) { value,state,_ in state = value.translation.height }
                .onEnded { v in
                    let y = v.translation.height
                    if open && mind && abs(y) >= 5 && (expanded || y > -38) {
                        if abs(y) >= 38 { withAnimation(animation) { expanded.toggle() } }
                        return
                    }
                    toggle(abs(y) < 5 ? !open : (open ? y > -35 : y > 35))
                })
            .accessibilityLabel(ru ? "Активность токенов" : "Token activity")
            .accessibilityAction { toggle(!open) }
    }
    private var tabs: some View {
        HStack(spacing:4) {
            ForEach(0..<3,id:\.self) { i in
                Button {
                    withAnimation(animation) { mode = i }
                } label: {
                    Text((ru ? ["По дням","По неделям","Нарастающим итогом"] : ["Daily","Weekly","Cumulative"])[i])
                        .font(.system(size:12,weight:.semibold)).padding(.horizontal,13).frame(height:32)
                        .foregroundColor(mode == i ? bg : fg.opacity(0.7))
                        .background {
                            if mode == i { Capsule().fill(fg).matchedGeometryEffect(id:"tab",in:motion) }
                        }.contentShape(Rectangle())
                }
            }
        }
    }
    private var sheet: some View {
        VStack(alignment:.leading,spacing:10) {
            HStack {
                Button { withAnimation(animation) { menu = 3; done = true } } label: {
                    HStack {
                        Text(mind ? "Mind" : section).font(.system(size:19,weight:.semibold))
                        Image(systemName:"chevron.down").foregroundColor(.secondary).rotationEffect(.degrees(menu == 3 ? 180 : 0))
                    }
                }.frame(height:28)
                DrawerDragArea().frame(maxWidth: .infinity).frame(height: 28)
                if !mind {
                    Button { year -= 1 } label: { Image(systemName:"chevron.left").frame(width:26,height:28) }.disabled(year <= earliest)
                    Text(String(year)).bold()
                    Button { year += 1 } label: { Image(systemName:"chevron.right").frame(width:26,height:28) }.disabled(year >= Calendar.current.component(.year,from:Date()))
                }
            }
            if mind {
                MindView(ru:ru,light:light,accounts:accounts,expanded:$expanded,close:{toggle(false)})
                    .frame(width:552,height:sheetHeight-94).transition(.opacity)
            } else {
                tabs
                ActivityPlot(days:days,year:year,mode:mode,ink:fg,ru:ru,price:price).frame(height:98).padding(.top,6)
                HStack {
                    Text(loading ? "…" : total.tokens.formatted() + (ru ? " токенов" : " tokens")).font(.system(size:15,weight:.semibold))
                    Spacer()
                    Text((ru ? "Дней с активностью · " : "Active days · ") + String(days.count)).foregroundColor(.secondary)
                }
                VStack(alignment:.leading,spacing:7) {
                    Button(price(total)) { withAnimation(animation) { menu = 2; done = true } }
                        .font(.system(size:15,weight:.semibold)).help(ru ? "Оценка API Standard · Выбрать валюту" : "Standard API estimate · Choose currency")
                    HStack {
                        Button { withAnimation(animation) { menu = 1; done = true } } label: {
                            HStack { Text(name(selected)).lineLimit(1); Image(systemName:"chevron.down").rotationEffect(.degrees(menu == 1 ? 180 : 0)) }
                        }.help(ru ? "По создателю сессии" : "By session creator")
                        Spacer()
                        if report.incomplete { Text(ru ? "История неполная" : "Partial history") }
                    }.foregroundColor(.secondary)
                }
            }
        }.padding(.horizontal,24).padding(.top,20).padding(.bottom,36)
        .frame(width:600,height:sheetHeight,alignment:.top)
        .overlay(alignment: .top) { DrawerDragArea().frame(height: 20) }
        .background(bg,in:RoundedRectangle(cornerRadius:26))
    }
    private var picker: some View {
        let money = menu == 2
        let sections = menu == 3
        let items = sections ? [section,"Mind"] : money ? ActivityReport.currencies.filter { report.fx[$0] != nil } : ids
        return ScrollView(showsIndicators:false) {
            VStack(spacing:0) {
                ForEach(items,id:\.self) { key in
                    let chosen = key == (sections ? (mind ? "Mind" : section) : money ? currency : selected)
                    Button {
                        withAnimation(animation) {
                            if sections { mind = key == "Mind"; expanded = false }
                            else if money { currency = key } else { selected = key }
                            menu = 0
                        }
                    } label: {
                        Text((sections || money) ? key : name(key)).lineLimit(1).frame(maxWidth:.infinity).frame(height:36)
                            .foregroundColor(chosen ? bg : fg).background(chosen ? fg : Color.clear,in:Capsule()).contentShape(Rectangle())
                    }
                }
            }
        }.frame(width:sections ? 196 : money ? 154 : 245,height:CGFloat(min(items.count,money ? 9 : 5)*36))
        .padding(6).background(bg,in:RoundedRectangle(cornerRadius:18))
        .overlay(RoundedRectangle(cornerRadius:18).stroke(fg.opacity(0.22)))
        .padding(.leading,18).padding(.top,sections ? 52 : money ? 268 : 292)
        .frame(maxWidth:.infinity,alignment:.leading).transition(.opacity.combined(with:.offset(y:-8)))
    }
    private var guide: some View {
        VStack(spacing:16) {
            if !open { Image(systemName:"arrow.up").font(.system(size:56,weight:.light)) }
            Text(open ? (ru ? "Активность токенов" : "Token activity") : (ru ? "Смотри!" : "Look!")).font(.system(size:open ? 30 : 40,weight:.bold))
            Text(open ? (ru ? "Тут ты можешь посмотреть, сколько токенов и в какие дни ты потратил на своих аккаунтах." : "See how many tokens you used each day across your accounts.") : (ru ? "А у нас тут появилась шторка,\nпопробуй её открыть." : "We added a new drawer.\nTry opening it!"))
                .font(.system(size:18)).multilineTextAlignment(.center).frame(width:390).foregroundColor(fg.opacity(0.8))
            Button {
                if open { done = true } else { toggle(true) }
            } label: {
                Text(open ? (ru ? "Понятно" : "Got it") : (ru ? "Открыть шторку" : "Open drawer"))
                    .bold().padding(.horizontal,26).frame(height:44).foregroundColor(bg).background(fg,in:Capsule())
            }
        }.padding(.top,open ? 390 : 55)
    }
    var body: some View {
        ZStack(alignment:.top) {
            if open || tour || drag > 0 {
                (tour ? (light ? Color.white : Color.black).opacity(0.95) : Color.black.opacity(0.64))
                    .onTapGesture { if tour { done = true } else { toggle(false) } }
            }
            if tour { guide }
            ZStack(alignment:.bottom) {
                if open || drag > 0 { sheet }
                grip
            }.frame(height:sheetHeight,alignment:.bottom)
            .offset(y:sheetOffset)
            .animation(animation, value: expanded)
            if menu != 0 {
                Color.clear.contentShape(Rectangle()).onTapGesture { withAnimation(animation) { menu = 0 } }
                picker
            }
        }.frame(width:600,height:710,alignment:.top).clipped().buttonStyle(.plain)
        .task(id:open) {
            guard open else { return }
            loading = true
            let task = Task.detached(priority:.utility) {
                var result = ActivityReport()
                result.scan()
                return result
            }
            var result = await task.value
            guard !Task.isCancelled else { return }
            report = result
            loading = false
            await result.rates()
            guard !Task.isCancelled else { return }
            if report.prices == result.prices { report = result; return }
            let priced = result
            let updated = await Task.detached(priority:.utility) {
                var fresh = priced
                fresh.groups = [:]
                fresh.scan()
                return fresh
            }.value
            if !Task.isCancelled { report = updated }
        }
    }
}

private struct ActivityPlot: View {
    let days: [Date:ActivityValue]
    let year: Int
    let mode: Int
    let ink: Color
    let ru: Bool
    let price: (ActivityValue) -> String
    @State private var hint = ""
    var body: some View {
        let calendar = Calendar.current
        let first = calendar.date(from:DateComponents(year:year,month:1,day:1))!
        let next = calendar.date(byAdding:.year,value:1,to:first)!
        let offset = (calendar.component(.weekday,from:first)+5)%7
        let monday = calendar.date(byAdding:.day,value: -offset,to:first)!
        let length = calendar.dateComponents([.day],from:monday,to:next).day!
        let columns = (length+6)/7
        let dates = (0..<length).map { calendar.date(byAdding:.day,value:$0,to:monday)! }
        let daily = dates.map { days[$0] ?? ActivityValue() }
        var weeks = Array(repeating:ActivityValue(),count:columns)
        var cumulative = daily
        for i in daily.indices {
            weeks[i/7].add(daily[i])
            if i > 0 { let prior = cumulative[i-1]; cumulative[i].add(prior) }
        }
        let values = mode == 0 ? daily : (mode == 1 ? weeks : cumulative)
        let peak = Double(max(1,values.map(\.tokens).max() ?? 1))
        let months = ru ? ["янв","фев","мар","апр","май","июн","июл","авг","сен","окт","ноя","дек"] : ["Jan","Feb","Mar","Apr","May","Jun","Jul","Aug","Sep","Oct","Nov","Dec"]
        return GeometryReader { geo in
            let step = geo.size.width/CGFloat(columns)
            Canvas { ctx,_ in
                var line = Path()
                line.move(to:CGPoint(x:0,y:70))
                for i in dates.indices where i >= offset && calendar.component(.day,from:dates[i]) == 1 {
                    let month = calendar.component(.month,from:dates[i])-1
                    ctx.draw(Text(months[month]).font(.system(size:10)).foregroundColor(.secondary),at:CGPoint(x:CGFloat(i/7)*step,y:84),anchor:.leading)
                }
                for i in values.indices {
                    let ratio = CGFloat(Double(values[i].tokens)/peak)
                    if mode == 2 {
                        if dates[i] <= Date() { line.addLine(to:CGPoint(x:CGFloat(i+1)*step/7,y:70-68*ratio)) }
                        continue
                    }
                    if mode == 0 && i < offset { continue }
                    let h: CGFloat = mode == 0 ? 8.3 : max(3,ratio*70)
                    let x = CGFloat(mode == 0 ? i/7 : i)*step
                    let y = mode == 0 ? CGFloat(i%7)*10.4 : 70-h
                    let rect = CGRect(x:x,y:y,width:step-2,height:h)
                    let alpha = ratio > 0 ? 0.25+0.75*sqrt(Double(ratio)) : 0.14
                    ctx.fill(Path(roundedRect:rect,cornerRadius:2.5),with:.color(ink.opacity(alpha)))
                }
                if mode == 2 { ctx.stroke(line,with:.color(ink),lineWidth:2) }
            }
            .contentShape(Rectangle())
            .onContinuousHover { phase in
                guard case .active(let point) = phase, point.y < 73 else { hint = ""; return }
                let col = Int(point.x/step)
                let i = mode == 1 ? col : (mode == 2 ? Int(point.x/step*7) : col*7+Int(point.y/10.4))
                guard values.indices.contains(i),mode == 1 || i >= offset else { hint = ""; return }
                let day = mode == 1 ? max(first,dates[col*7]) : dates[i]
                guard day <= Date() else { hint = ""; return }
                var date = day.formatted(date:.abbreviated,time:.omitted)
                if mode == 1 { date += " – " + min(Date(),dates[min(length-1,col*7+6)]).formatted(date:.abbreviated,time:.omitted) }
                hint = date + " · " + values[i].tokens.formatted() + " · " + price(values[i])
            }
            .overlay(alignment:.top) {
                if !hint.isEmpty {
                    Text(hint).font(.system(size:11)).padding(8).background(.regularMaterial,in:Capsule()).offset(y: -36).allowsHitTesting(false)
                }
            }
        }
    }
}
