// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import SwiftUI
import AppKit

struct Words {
    let ru: Bool
    func text(_ key: String) -> String {
        let pairs: [String: (String, String)] = [
            "accounts": ("Аккаунты", "Accounts"), "saved": ("Сохранённые аккаунты", "Saved accounts"), "add": ("Добавить", "Add"),
            "open": ("Открыть Codex", "Open Codex"), "switch": ("Переключить", "Switch"), "current": ("Сейчас", "Current"),
            "note": ("Добавить заметку", "Add a note"), "subscription": ("Подписка", "Subscription"), "settings": ("Настройки", "Settings"),
            "system": ("Система", "System"), "appearance": ("Оформление", "Appearance"), "other": ("Прочее", "Other"),
            "resetNews": ("Анонсы сбросов от Tibo", "Reset announcements from Tibo"),
            "auto": ("Автосмена", "Auto-switch"),
            "enable": ("Включить", "Enable"),
            "autoDescription": ("Автоматически переключаться на другой аккаунт, когда заканчиваются лимиты.", "Automatically switch to another account when you reach a usage limit."),
            "autoWarning": ("Автоматический перезапуск Codex может прервать выполняемые задачи.", "Restarting Codex automatically may interrupt running tasks."),
            "startup": ("Запускать при входе в систему", "Launch at login"), "hidden": ("Запускать скрытым", "Start in menu bar"),
            "notifications": ("Уведомления", "Notifications"), "fiveHour": ("Пятичасовой лимит", "Five-hour limit"),
            "weekly": ("Недельный лимит", "Weekly limit"), "expiry": ("Окончание подписки", "Subscription expiry"),
            "dark": ("Тёмная", "Dark"), "light": ("Светлая", "Light"), "usage": ("Анонимная статистика действий", "Share anonymous usage counts"), "restore": ("Вернуть предыдущий вход", "Restore previous"),
            "data": ("Папка данных", "Data folder"), "support": ("Поддержать :>", "Support :>"),
            "account": ("Аккаунт", "Account"), "name": ("Имя", "Name"), "notes": ("Заметка", "Note"),
            "cancel": ("Отмена", "Cancel"), "save": ("Сохранить", "Save"), "remove": ("Удалить аккаунт?", "Remove account?"),
            "delete": ("Удалить", "Remove"), "switchTitle": ("Переключить аккаунт?", "Switch account?"),
            "switchBody": ("Codex перезапустится. Заверши текущие задачи перед переключением.", "Codex will restart. Finish running tasks before switching."),
            "empty": ("Добавь аккаунт через ChatGPT.\nТекущий вход Codex сохранится автоматически.", "Add an account through ChatGPT.\nYour current Codex sign-in is saved automatically."),
            "login": ("Заверши вход в браузере", "Finish signing in in your browser"), "okay": ("Понятно", "OK"),
            "error": ("Не получилось", "Something went wrong"), "reset": ("Сброс через", "Resets in"), "waiting": ("Ожидаем сброс", "Waiting for reset"),
            "resetCount": ("Сбросы: ", "Resets: "),
            "resetCountHelp": ("Доступные сбросы лимитов Codex", "Available Codex limit resets"),
            "invalidAuth": ("Войди в Codex через ChatGPT и попробуй снова.", "Sign in to Codex with ChatGPT and try again."),
            "dataError": ("Не удалось открыть данные приложения. Проверь доступ к папке.", "Could not open app data. Check folder permissions."),
            "keychainError": ("Разреши Codex Switch доступ к связке ключей macOS и повтори действие.", "Allow Codex Switch to access your macOS keychain and try again."),
            "missingAccount": ("Вход не найден. Добавь аккаунт ещё раз.", "Sign-in not found. Add the account again."),
            "ephemeralAuth": ("Текущий вход Codex не сохраняется на диске. Включи сохранение входа в настройках Codex.", "Codex is using a temporary sign-in. Enable saved sign-in in Codex settings."),
            "busy": ("Дождись завершения текущего действия.", "Wait for the current action to finish."),
            "stopError": ("Не удалось закрыть Codex. Закрой его и попробуй снова.", "Could not close Codex. Quit it and try again."),
            "launchError": ("Codex не запустился. Предыдущий вход восстановлен.", "Codex did not open. Your previous sign-in was restored."),
            "switchError": ("Codex не сохранил выбранный вход. Предыдущий вход восстановлен.", "Codex did not keep the selected sign-in. Your previous sign-in was restored."),
            "rollbackBlocked": ("Закрой Codex, затем выбери «Вернуть предыдущий вход» в настройках.", "Quit Codex, then choose Restore previous in settings."),
            "codexMissing": ("Установи Codex в папку «Программы» и открой его один раз.", "Install Codex in Applications and open it once."),
            "loginError": ("Вход не завершён. Попробуй добавить аккаунт ещё раз.", "Sign-in was not completed. Try adding the account again."),
            "loginTimeout": ("Время входа вышло. Попробуй ещё раз.", "Sign-in timed out. Try again."),
            "startupError": ("Разреши автозапуск в Системных настройках → Основные → Объекты входа.", "Allow launch at login in System Settings → General → Login Items."),
            "networkError": ("Не удалось обновить данные. Попробуй позже.", "Could not refresh data. Try again later."),
            "loginAgain": ("Добавь аккаунт заново, чтобы обновить вход.", "Add the account again to refresh its sign-in.")
            , "signInRequired": ("Этот вход больше не действует. Нажми «Добавить» и войди именно в нужный аккаунт. Текущий Codex не закрыт.", "This sign-in is no longer valid. Click Add and sign in to the account you want. Your current Codex session remains open.")
            , "verifyError": ("Не удалось проверить вход. Текущий Codex не закрыт. Проверь подключение и повтори попытку.", "Could not check this sign-in. Your current Codex session remains open. Check your connection and try again.")
            , "verifyIdentityError": ("Проверка вернула другой аккаунт. Переключение отменено, текущий Codex не закрыт.", "The sign-in check returned a different account. Switching was cancelled and your current Codex session remains open.")
        ]
        guard let pair = pairs[key] else { return ru ? "Повтори действие. Если ошибка остаётся, перезапусти приложение." : "Try again. If the error persists, restart the app." }
        return ru ? pair.0 : pair.1
    }
}

struct PressStyle: ButtonStyle {
    @Environment(\.accessibilityReduceMotion) private var reduced
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.contentShape(Rectangle()).scaleEffect(configuration.isPressed && !reduced ? 0.97 : 1).opacity(configuration.isPressed ? 0.75 : 1).animation(.easeOut(duration: 0.12), value: configuration.isPressed)
    }
}

struct Frost: NSViewRepresentable {
    func makeNSView(context: Context) -> NSVisualEffectView {
        let view = NSVisualEffectView()
        view.material = .hudWindow
        view.blendingMode = .withinWindow
        view.state = .active
        return view
    }
    func updateNSView(_ nsView: NSVisualEffectView, context: Context) {}
}

enum Panel: Equatable {
    case autoWarning, settings, avatar(String), edit(String), remove(String), select(String), login, error, update
}

struct MainView: View {
    @ObservedObject var model: AppModel
    @ObservedObject var updates: MacAppUpdates
    init(model: AppModel) { self.model = model; self.updates = model.updates }
    @Environment(\.accessibilityReduceMotion) private var reduced
    @Namespace private var shared
    @State private var panel: Panel?
    @StateObject private var feedback = Feedback()
    @AppStorage("ShareUsage") private var shareUsage = false
    private let pollTimer = Timer.publish(every: 900, on: .main, in: .common).autoconnect()
    @AppStorage("AccountLayout") private var layoutMode = 0
    private var compact: Bool { layoutMode != 0 }
    private var tiled: Bool { layoutMode == 2 }
    private var layoutButton: some View {
        let tip = words.ru ? ["Показать списком", "Показать сеткой", "Показать карточками"] : ["Show as list", "Show as grid", "Show as cards"]
        let index = (0...2).contains(layoutMode) ? layoutMode : 0
        return Button {
            let next = (index + 1) % 3
            let transition: Animation = next == 1 ? .easeOut(duration: 0.28) : next == 2 ? .easeInOut(duration: 0.36) : .spring(response: 0.38, dampingFraction: 0.92)
            withAnimation(reduced ? nil : transition) { feedback.count("AccountView"); layoutMode = next }
        } label: {
            ZStack {
                if tiled {
                    VStack(spacing: 4) {
                        ForEach(0..<2, id: \.self) { _ in
                            HStack(spacing: 4) { Circle().frame(width: 6, height: 6); Circle().frame(width: 6, height: 6) }
                        }
                    }
                } else if compact {
                    VStack(spacing: 2) {
                        ForEach(0..<4, id: \.self) { _ in Capsule().frame(width: 16, height: 2) }
                    }
                } else {
                    VStack(spacing: 3) {
                        ForEach(0..<2, id: \.self) { _ in Capsule().strokeBorder(lineWidth: 2).frame(width: 16, height: 6.5) }
                    }
                }
            }.frame(width: 36, height: 36).foregroundStyle(secondary).contentShape(Rectangle())
        }.buttonStyle(PressStyle()).help(tip[index]).accessibilityLabel(Text(tip[index]))
    }
    @State private var category = "system"
    @State private var hiddenEmails: Set<String> = []
    @State private var name = ""
    @State private var note = ""
    @State private var themeLocked = false
    private var words: Words { Words(ru: model.preferences.language == "ru") }
    private var light: Bool { model.preferences.light }
    private var background: Color { light ? Color(red: 0.97, green: 0.97, blue: 0.97) : .black }
    private var foreground: Color { light ? Color(white: 0.08) : .white }
    private var secondary: Color { light ? Color(white: 0.36) : Color(white: 0.64) }
    private var card: Color { light ? .white : Color(white: 0.055) }
    private var row: Color { light ? Color(white: 0.94) : Color(white: 0.095) }
    private var actionFill: Color { light ? Color(white: 0.08) : .white }
    private var actionText: Color { light ? .white : .black }
    private var motion: Animation { .easeInOut(duration: reduced ? 0.1 : 0.22) }

    var body: some View {
        ZStack {
            background
            content.blur(radius: panel != nil || feedback.form != nil ? 9 : 0).disabled(feedback.form != nil).allowsHitTesting(panel == nil && feedback.form == nil).accessibilityHidden(panel != nil || feedback.form != nil)
            ActivityDrawer(accounts: model.accounts, ru: words.ru, light: light).disabled(feedback.form != nil).allowsHitTesting(panel == nil && feedback.form == nil)
            if let panel = panel {
                ZStack {
                    Frost().opacity(light ? 0.65 : 0.55)
                    Color.black.opacity(light ? 0.08 : 0.2)
                }
                .contentShape(Rectangle()).onTapGesture { close() }.transition(.opacity)
                overlay(panel).zIndex(2)
            }
            if let form = feedback.form {
                FeedbackSheet(state:feedback,f:form,root:model.root,ru:words.ru,light:light)
                    .id(form.id).zIndex(3).transition(reduced ? .opacity : .opacity.combined(with:.scale(scale:0.94)))
            }
        }
        .frame(width: 620, height: 730)
        .foregroundStyle(foreground)
        .font(.system(size: 13))
        .preferredColorScheme(light ? .light : .dark)
        .clipShape(RoundedRectangle(cornerRadius: 28, style: .continuous))
        .animation(motion,value:feedback.form?.Id)
        .onExitCommand { if feedback.form != nil { feedback.close() } else { close() } }
        .onReceive(pollTimer) { _ in checkFeedback() }
        .onChange(of:feedback.form?.Id) { id in
            model.autoPaused = id != nil || (panel != nil && panel != .settings)
            if id == nil { presentUpdate() }
        }
        .onChange(of: model.login != nil) { value in withAnimation(motion) { panel = value ? .login : nil } }
        .onChange(of: model.error) { value in if value != nil { withAnimation(motion) { panel = .error } } }
        .onChange(of: model.preferences.light) { _ in model.updatePreferences() }
        .onChange(of: model.preferences.language) { _ in model.updatePreferences() }
        .onChange(of: updates.offer) { _ in presentUpdate() }
        .onChange(of: model.busy) { _ in presentUpdate() }
        .onChange(of: panel) { value in
            model.autoPaused = feedback.form != nil || (value != nil && value != .settings)
            if value == nil { presentUpdate() }
        }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in presentUpdate() }
        .onAppear {
            #if DIAGNOSTICS
            if CommandLine.arguments.contains("--feedback") {
                feedback.form = FeedbackForm(Id:"preview",Title:"Как вам Codex Switch?",Body:"",Prompt:"Ваш отзыв",Submit:"Отправить",Stars:true,Text:true,Git:true,RequireStars:false,RequireText:false,Required:CommandLine.arguments.contains("--required"))
            }
            if CommandLine.arguments.contains("--settings") { panel = .settings }
            if CommandLine.arguments.contains("--update") { panel = .update }
            #else
            DispatchQueue.main.asyncAfter(deadline:.now()+5) { checkFeedback() }
            #endif
        }
        .background {
            Button("") { guard feedback.form == nil else { return }; feedback.count("Refresh"); Task { await model.refresh() } }.keyboardShortcut("r", modifiers: .command).hidden()
        }
    }
    private var content: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 9) {
                Image(nsImage: applicationIcon()).resizable().frame(width: 28, height: 28).clipShape(RoundedRectangle(cornerRadius: 8))
                Text("Codex Switch").font(.system(size: 13, weight: .medium))
                Button { withAnimation(.easeOut(duration: 0.16)) { feedback.count("LanguageToggle"); model.preferences.language = words.ru ? "en" : "ru" } } label: {
                    HStack(spacing: 5) { CoolGlyph("Globe").frame(width: 17, height: 17); Text(words.ru ? "RU" : "EN").font(.system(size: 10, weight: .medium)) }.foregroundStyle(secondary)
                }.buttonStyle(PressStyle()).help(words.ru ? "English" : "Русский").accessibilityLabel("Change language")
                Spacer()
                Button { NSApp.keyWindow?.miniaturize(nil) } label: { CoolGlyph("Minimize").frame(width: 18, height: 18).padding(5) }.buttonStyle(PressStyle()).accessibilityLabel("Minimize")
                Button { NSApp.keyWindow?.performClose(nil) } label: { CoolGlyph("Close").frame(width: 20, height: 20).padding(5) }.buttonStyle(PressStyle()).accessibilityLabel("Close")
            }.frame(height: 38).padding(.bottom, 17)
            HStack(alignment: .center, spacing: 8) {
                Text(words.text("accounts")).font(.system(size: 32, weight: .bold, design: .default)).tracking(-0.9)
                Button { toggleTheme() } label: { CoolGlyph(light ? "Sun" : "Moon").frame(width: 22, height: 22).padding(5).foregroundStyle(secondary) }.buttonStyle(PressStyle()).disabled(themeLocked).accessibilityLabel(words.text(light ? "dark" : "light"))
                Spacer()
                Button { feedback.count("Add"); model.add() } label: { HStack(spacing: 6) { CoolGlyph("Add").frame(width: 18, height: 18); Text(words.text("add")) }.fontWeight(.semibold).padding(.horizontal, 17).frame(height: 40).background(actionFill, in: Capsule()).foregroundStyle(actionText) }.buttonStyle(PressStyle()).disabled(model.busy || model.login != nil)
                layoutButton
                Button { feedback.count("Refresh"); Task { await model.refresh() } } label: { CoolGlyph("Refresh").frame(width: 20, height: 20).padding(8).foregroundStyle(secondary) }.buttonStyle(PressStyle()).disabled(model.refreshing || model.busy).accessibilityLabel("Refresh accounts")
            }
            Text(accountsCaption).font(.system(size: 12)).foregroundStyle(secondary).padding(.top, 5).padding(.bottom, 20)
            if let item = model.announcement { resetPin(item) }
            ScrollView {
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10, alignment: .top), count: tiled && !model.accounts.isEmpty ? 2 : 1), spacing: compact ? 10 : 12) {
                    if model.accounts.isEmpty {
                        Text(words.text("empty")).font(.system(size: 14)).foregroundStyle(secondary).multilineTextAlignment(.center).lineSpacing(7).frame(maxWidth: .infinity).padding(.vertical, 32).background(card, in: RoundedRectangle(cornerRadius: 25))
                    }
                    ForEach(model.accounts) { account in accountCard(account) }
                }.padding(.bottom, 12)
            }.scrollIndicators(.hidden)
            HStack {
                Spacer()
                Link("Original Codex Switch by swix", destination: URL(string: "https://github.com/2bekind/codex-switch")!)
                    .font(.system(size: 13, weight: .semibold)).foregroundStyle(foreground)
                Spacer()
                Button { feedback.count("Settings"); withAnimation(motion) { panel = .settings } } label: {
                    CoolGlyph("Settings").frame(width: 22, height: 22).padding(9).foregroundStyle(secondary)
                }.buttonStyle(PressStyle()).help(words.text("settings")).accessibilityLabel(words.text("settings"))
            }.frame(height: 39)
        }.padding(.horizontal, 24).padding(.top, 12).padding(.bottom, 13)
    }
    private func resetPin(_ item: ResetAnnouncement) -> some View {
        HStack(spacing: 12) {
            Text(item.label(ru: words.ru, now: Date())).fontWeight(.semibold).padding(.horizontal, 11).padding(.vertical, 5).background(actionFill, in: Capsule()).foregroundStyle(actionText)
            Text(words.ru ? "Сброс лимитов Codex" : "Codex limit reset").font(.system(size: 14, weight: .semibold))
            Spacer()
            Button("Tibo") { NSWorkspace.shared.open(item.url) }.buttonStyle(PressStyle()).foregroundStyle(secondary).help(words.ru ? "Открыть пост Tibo в X" : "Open Tibo’s post on X")
            Button { model.hideReset() } label: { CoolGlyph("Close").frame(width: 18, height: 18).padding(7).foregroundStyle(secondary) }
                .buttonStyle(PressStyle()).help(words.ru ? "Скрыть до завтра" : "Hide until tomorrow").accessibilityLabel(words.ru ? "Скрыть до завтра" : "Hide until tomorrow")
        }.padding(.leading, 12).padding(.trailing, 6).frame(height: 48).background(row, in: RoundedRectangle(cornerRadius: 16)).padding(.bottom, 12)
    }
    private var accountsCaption: String {
        let count = model.accounts.count
        if !words.ru { return "\(count) saved account\(count == 1 ? "" : "s")" }
        let suffix = count % 10 == 1 && count % 100 != 11 ? "аккаунт" : (2...4).contains(count % 10) && !(12...14).contains(count % 100) ? "аккаунта" : "аккаунтов"
        return "\(count) \(suffix)"
    }
    private func avatar(_ account: SavedAccount, large: Bool = false) -> some View {
        Group {
            if let image = model.avatar(account) { Image(nsImage: image).resizable().scaledToFill() }
            else { ZStack { Color(white: 0.91); Text(String(account.name.prefix(1)).uppercased()).font(.system(size: large ? 110 : 25, weight: .medium)).foregroundStyle(Color.black) } }
        }
        .frame(width: large ? 350 : (compact ? 42 : 58), height: large ? 350 : (compact ? 42 : 58))
        .clipShape(RoundedRectangle(cornerRadius: large ? 72 : (compact ? 14 : 19), style: .continuous))
    }
    private func accountCard(_ account: SavedAccount) -> some View {
        VStack(alignment: .leading, spacing: compact ? 10 : 21) {
            HStack(alignment: .top, spacing: compact ? 10 : 14) {
                Button { withAnimation(motion) { panel = .avatar(account.id) } } label: {
                    avatar(account).matchedGeometryEffect(id: "avatar-" + account.id, in: shared, isSource: panel != .avatar(account.id))
                }.buttonStyle(PressStyle()).accessibilityLabel("Open avatar")
                VStack(alignment: .leading, spacing: 5) {
                    HStack(spacing: 7) {
                        Text(account.name).font(.system(size: compact ? 16 : 21, weight: .bold)).lineLimit(1)
                        if account.paid { ZStack { Circle().fill(account.plan.lowercased().hasPrefix("pro") ? Color(red: 0.91, green: 0.72, blue: 0.34) : Color(red: 0.38, green: 0.72, blue: 1)); Image(systemName: "checkmark").font(.system(size: 8, weight: .heavy)).foregroundStyle(.white) }.frame(width: 15, height: 15).accessibilityLabel(account.planTitle) }
                    }
                    Button { edit(account) } label: { Text(account.note.isEmpty ? words.text("note") : account.note).font(.system(size: 12)).foregroundStyle(secondary).lineLimit(compact ? 1 : 2) }.buttonStyle(.plain)
                    if layoutMode != 1 { HStack(spacing: 5) {
                        if !hiddenEmails.contains(account.id) { Text(account.email).font(.system(size: 12)).lineLimit(1).truncationMode(.middle).transition(.opacity.combined(with: .scale(scale: 0.8, anchor: .trailing))) }
                        Button { withAnimation(motion) { if hiddenEmails.contains(account.id) { hiddenEmails.remove(account.id) } else { hiddenEmails.insert(account.id) } } } label: {
                            CoolGlyph(hiddenEmails.contains(account.id) ? "Hide" : "Show").frame(width: 17, height: 17)
                        }.buttonStyle(PressStyle()).accessibilityLabel(hiddenEmails.contains(account.id) ? "Show email" : "Hide email")
                    }.foregroundStyle(secondary).frame(minHeight: 19, alignment: .leading) }
                }
                Spacer(minLength: 0)
                if layoutMode == 1 { accountActions(account) } else if !tiled {
                let resets = model.needsRefresh.contains(account.id) ? nil : account.availableResets
                Text(words.text("resetCount") + (resets.map { String($0) } ?? "—"))
                    .font(.system(size: 13, weight: .semibold)).foregroundStyle(foreground)
                    .monospacedDigit().lineLimit(1).fixedSize(horizontal: true, vertical: false)
                    .padding(.horizontal, 10).frame(height: 27)
                    .background(row, in: RoundedRectangle(cornerRadius: 9))
                    .help(words.text("resetCountHelp"))
                }
            }
            let showSubscription = account.days != nil || account.business
            if showSubscription || !account.limits.isEmpty {
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), alignment: .leading), count: tiled ? 1 : min(3, max(1, account.limits.count + (showSubscription ? 1 : 0)))), alignment: .leading, spacing: compact ? 8 : 16) {
                    if let days = account.days {
                        meter(title: words.text("subscription"), fraction: min(1, Double(days) / 31), value: words.ru ? "\(days) \(dayWord(days))" : "\(days) day\(days == 1 ? "" : "s")", hint: expiryHint(account))
                    } else if account.business {
                        meter(title: words.text("subscription"), fraction: 0, value: words.ru ? "Дата недоступна" : "Date unavailable", hint: "")
                    }
                    ForEach(account.limits) { limit in
                        meter(title: limitTitle(limit), fraction: limit.remaining / 100, value: "\(Int(limit.remaining))%", hint: model.needsRefresh.contains(account.id) ? (words.ru ? "Данные устарели" : "Last known data") : resetHint(limit))
                    }
                }.frame(minHeight: tiled ? 89 : nil)
            } else if tiled { Color.clear.frame(height: 89) }
            if layoutMode != 1 { accountActions(account) }
        }.padding(compact ? 14 : 21).frame(maxWidth: .infinity, minHeight: tiled ? 240 : nil, alignment: .topLeading)
        .background(card, in: RoundedRectangle(cornerRadius: compact ? 19 : 25, style: .continuous))
    }
    private func accountActions(_ account: SavedAccount) -> some View {
            HStack(spacing: compact ? 9 : 11) {
                if !compact { Text(model.active == account.id ? words.text("current") : account.planTitle).font(.system(size: 11, weight: .medium)).foregroundStyle(account.paid || model.active == account.id ? Color(red: 0.45, green: 0.76, blue: 1) : secondary).padding(.horizontal, 11).frame(height: 27).background(row, in: RoundedRectangle(cornerRadius: 10)) }
                Button { edit(account) } label: { CoolGlyph("Edit").frame(width: 18, height: 18).foregroundStyle(secondary) }.buttonStyle(PressStyle()).accessibilityLabel(words.text("account"))
                Button { withAnimation(motion) { panel = .remove(account.id) } } label: { CoolGlyph("Trash").frame(width: 17, height: 17).foregroundStyle(secondary) }.buttonStyle(PressStyle()).disabled(model.busy && model.preferences.autoSwitch).accessibilityLabel(words.text("delete"))
                if layoutMode != 1 { Spacer() }
                Button {
                    if model.active == account.id { feedback.count("switch"); Task { await model.select(account) } }
                    else { withAnimation(motion) { panel = .select(account.id) } }
                } label: { Text(words.text(model.active == account.id ? "open" : "switch")).font(.system(size: 13, weight: .semibold)).lineLimit(1).padding(.horizontal, compact ? 8 : 20).frame(width: compact ? 126 : nil, height: compact ? 34 : 38).background(actionFill, in: Capsule()).foregroundStyle(actionText) }.buttonStyle(PressStyle()).disabled(model.busy)
            }
    }
    private func meter(title: String, fraction: Double, value: String, hint: String) -> some View {
        VStack(alignment: .leading, spacing: compact ? 4 : 7) {
            HStack { Text(title).font(.system(size: 11, weight: .medium)).foregroundStyle(secondary).lineLimit(1)
                if compact { Spacer(minLength: 2); Text(value).font(.system(size: 11, weight: .semibold)).lineLimit(1) }
            }
            GeometryReader { proxy in
                ZStack(alignment: .leading) { Capsule().fill(foreground.opacity(0.13)); Capsule().fill(foreground).frame(width: max(0, proxy.size.width * max(0, min(1, fraction)))) }
            }.frame(height: 4)
            if !compact { Text(value).font(.system(size: 13, weight: .semibold)).monospacedDigit()
            Text(hint).font(.system(size: 10)).foregroundStyle(secondary).lineLimit(1) }
        }.help(hint)
    }
    @ViewBuilder private func overlay(_ value: Panel) -> some View {
        switch value {
        case .update:
            VStack(spacing: 18) {
                Image(nsImage: applicationIcon()).resizable().frame(width: 52, height: 52).clipShape(RoundedRectangle(cornerRadius: 14))
                Text((words.ru ? "Вышло новое обновление " : "A new update is available ") + (updates.offer?.version ?? "1.9.2")).font(.system(size: 27, weight: .semibold)).multilineTextAlignment(.center).fixedSize(horizontal: false, vertical: true)
                if updates.failed { Text(words.ru ? "Не удалось обновить. Проверь подключение и доступ к папке приложения, затем попробуй ещё раз." : "Could not update. Check your connection and access to the app folder, then try again.").foregroundStyle(secondary).multilineTextAlignment(.center) }
                Button { updates.install() } label: {
                    Text(updates.installing ? (words.ru ? "Установка…" : "Installing…") : updates.downloading ? (words.ru ? "Скачивание… " : "Downloading… ") + "\(Int(updates.progress * 100))%" : (words.ru ? "Обновить" : "Update")).fontWeight(.semibold).frame(minWidth: 180).frame(height: 42).background(actionFill, in: Capsule()).foregroundStyle(actionText)
                }.buttonStyle(PressStyle()).disabled(updates.downloading)
                Button { close() } label: { Text(words.ru ? "Попозже" : "Later").foregroundStyle(secondary).padding(8) }.buttonStyle(PressStyle()).disabled(updates.installing)
            }.padding(30).frame(width: 438).background(background, in: RoundedRectangle(cornerRadius: 26)).onTapGesture {}.transition(reduced ? .opacity : .scale(scale: 0.96).combined(with: .opacity))
        case .autoWarning:
            dialog(title: words.text("auto")) {
                Text(words.text("autoWarning")).foregroundStyle(secondary).lineSpacing(5)
                HStack { Spacer(); secondaryButton("cancel") { panel = .settings }; primaryButton("enable") { panel = .settings; model.setAuto(true) } }
            }
        case .settings: settings.transition(reduced ? .opacity : .scale(scale: 0.07, anchor: .bottomTrailing).combined(with: .opacity))
        case .avatar(let id):
            if let account = model.accounts.first(where: { $0.id == id }) { avatar(account, large: true).matchedGeometryEffect(id: "avatar-" + id, in: shared, isSource: true).onTapGesture {}.transition(.opacity) }
        case .edit(let id):
            if let account = model.accounts.first(where: { $0.id == id }) {
                dialog(title: words.text("account")) {
                    VStack(alignment: .leading, spacing: 8) {
                        Text(words.text("name")).font(.system(size: 11)).foregroundStyle(secondary)
                        TextField("", text: $name).textFieldStyle(.plain).font(.system(size: 16)).padding(14).background(row, in: RoundedRectangle(cornerRadius: 13)).accessibilityLabel(words.text("name"))
                        Text(words.text("notes")).font(.system(size: 11)).foregroundStyle(secondary).padding(.top, 8)
                        TextField("", text: $note, axis: .vertical).textFieldStyle(.plain).lineLimit(2...3).padding(14).background(row, in: RoundedRectangle(cornerRadius: 13)).accessibilityLabel(words.text("notes"))
                    }
                    HStack { Spacer(); secondaryButton("cancel") { close() }; primaryButton("save") { var edited = account; edited.name = String(name.trimmingCharacters(in: .whitespacesAndNewlines).prefix(80)); edited.note = String(note.trimmingCharacters(in: .whitespacesAndNewlines).prefix(500)); if !edited.name.isEmpty { model.save(edited); close() } } }
                }
            }
        case .remove(let id):
            dialog(title: words.text("remove")) { HStack { Spacer(); secondaryButton("cancel") { close() }; primaryButton("delete") { model.remove(id); close() } } }
        case .select(let id):
            dialog(title: words.text("switchTitle")) {
                Text(words.text("switchBody")).foregroundStyle(secondary).lineSpacing(5)
                HStack { Spacer(); secondaryButton("cancel") { close() }; primaryButton("switch") { close(); if let account = model.accounts.first(where: { $0.id == id }) { feedback.count("switch"); Task { await model.select(account) } } } }
            }
        case .login:
            dialog(title: words.text("login")) { ProgressView().controlSize(.small); HStack { Spacer(); secondaryButton("cancel") { model.cancelLogin(); close() } } }
        case .error:
            dialog(title: words.text("error")) { Text(words.text(model.error ?? "networkError")).foregroundStyle(secondary).lineSpacing(5); HStack { Spacer(); primaryButton("okay") { model.error = nil; close() } } }
        }
    }
    private var settings: some View {
        VStack(alignment: .leading, spacing: 23) {
            Text(words.text("settings")).font(.system(size: 27, weight: .bold))
            HStack(spacing: 4) {
                ForEach(["system", "appearance", "other"], id: \.self) { tab in
                    Button { withAnimation(motion) { category = tab } } label: {
                        Text(words.text(tab)).font(.system(size: 13, weight: .semibold)).frame(maxWidth: .infinity).frame(height: 38).foregroundStyle(category == tab ? actionText : secondary).background {
                            if category == tab { RoundedRectangle(cornerRadius: 13).fill(actionFill).matchedGeometryEffect(id: "settings-tab", in: shared) }
                        }
                    }.buttonStyle(.plain)
                }
            }.padding(4).background(row, in: RoundedRectangle(cornerRadius: 17))
            ZStack(alignment: .topLeading) {
                VStack(spacing: 10) {
                    if category == "system" {
                        settingToggle("startup", get: model.startup, set: { model.setStartup($0) })
                        settingToggle("hidden", get: model.preferences.hidden, enabled: model.startup, set: { model.preferences.hidden = $0; model.updatePreferences() })
                        settingToggle("auto", get: model.preferences.autoSwitch, set: { enabled in
                            if enabled && !model.preferences.autoWarned { panel = .autoWarning }
                            else { model.setAuto(enabled) }
                        })
                        Text(words.text("autoDescription")).font(.system(size: 11)).foregroundStyle(secondary).frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 14).fixedSize(horizontal: false, vertical: true)
                        settingToggle("resetNews", get: model.preferences.resetNews, set: { model.preferences.resetNews = $0; model.updatePreferences(); model.configureFeed() })
                        settingToggle("notifications", get: model.preferences.notifications, set: { model.preferences.notifications = $0; model.updatePreferences(); model.requestNotifications() })
                        VStack(spacing: 0) {
                            settingToggle("fiveHour", get: model.preferences.fiveHour, enabled: model.preferences.notifications, set: { model.preferences.fiveHour = $0; model.updatePreferences() })
                            settingToggle("weekly", get: model.preferences.weekly, enabled: model.preferences.notifications, set: { model.preferences.weekly = $0; model.updatePreferences() })
                            settingToggle("expiry", get: model.preferences.subscription, enabled: model.preferences.notifications, set: { model.preferences.subscription = $0; model.updatePreferences() })
                        }
                    } else if category == "appearance" {
                        HStack(spacing: 12) {
                            ForEach([false, true], id: \.self) { white in
                                Button { if light != white { toggleTheme() } } label: {
                                    VStack(spacing: 14) { CoolGlyph(white ? "Sun" : "Moon").frame(width: 30, height: 30); Text(words.text(white ? "light" : "dark")).fontWeight(.semibold) }.frame(maxWidth: .infinity).frame(height: 128).background(light == white ? actionFill : row, in: RoundedRectangle(cornerRadius: 22)).foregroundStyle(light == white ? actionText : foreground)
                                }.buttonStyle(PressStyle()).disabled(themeLocked)
                            }
                        }
                    } else {
                        settingToggle("usage", get: shareUsage, set: { shareUsage = $0 })
                        settingsAction("restore", icon: "Refresh") { close(); Task { await model.restore() } }
                        settingsAction("data", icon: "Folder") { NSWorkspace.shared.open(model.root) }
                        Button { NSWorkspace.shared.open(URL(string: "https://boosty.to/swixhub")!) } label: { Text(words.text("support")).fontWeight(.semibold).frame(maxWidth: .infinity).frame(height: 48).background(Color(red: 0.64, green: 0.91, blue: 0.73), in: RoundedRectangle(cornerRadius: 17)).foregroundStyle(.black) }.buttonStyle(PressStyle()).padding(.top, 6)
                    }
                }.id(category).transition(reduced ? .opacity : .opacity.combined(with: .offset(x: 10)))
            }.frame(height: category == "system" ? 475 : 345, alignment: .topLeading)
        }.padding(25).frame(width: 536).background(background, in: RoundedRectangle(cornerRadius: 28, style: .continuous)).contentShape(Rectangle()).onTapGesture {}
    }
    private func settingToggle(_ key: String, get: Bool, enabled: Bool = true, set: @escaping (Bool) -> Void) -> some View {
        Button { set(!get) } label: {
            HStack {
                Text(words.text(key)).font(.system(size: 13, weight: .medium))
                Spacer()
                Capsule().fill(get ? actionFill : foreground.opacity(0.18)).frame(width: 35, height: 21).overlay(alignment: get ? .trailing : .leading) { Circle().fill(get ? actionText : secondary).frame(width: 15, height: 15).padding(3) }
            }.padding(.horizontal, 14).frame(height: 46).background(row, in: RoundedRectangle(cornerRadius: 15)).opacity(enabled ? 1 : 0.35)
        }.buttonStyle(.plain).disabled(!enabled).accessibilityLabel(words.text(key)).accessibilityValue(get ? "On" : "Off").animation(motion, value: get)
    }
    private func settingsAction(_ key: String, icon: String, action: @escaping () -> Void) -> some View {
        Button(action: action) { HStack(spacing: 12) { CoolGlyph(icon).frame(width: 19, height: 19); Text(words.text(key)).fontWeight(.medium); Spacer(); Image(systemName: "chevron.right").font(.system(size: 10, weight: .semibold)).foregroundStyle(secondary) }.padding(.horizontal, 15).frame(height: 50).background(row, in: RoundedRectangle(cornerRadius: 16)) }.buttonStyle(PressStyle())
    }
    private func dialog<Content: View>(title: String, @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 22) { Text(title).font(.system(size: 25, weight: .bold)); content() }.padding(26).frame(width: 486).background(background, in: RoundedRectangle(cornerRadius: 27)).onTapGesture {}.transition(reduced ? .opacity : .scale(scale: 0.96).combined(with: .opacity))
    }
    private func primaryButton(_ key: String, action: @escaping () -> Void) -> some View { Button(action: action) { Text(words.text(key)).fontWeight(.semibold).padding(.horizontal, 19).frame(height: 38).background(actionFill, in: Capsule()).foregroundStyle(actionText) }.buttonStyle(PressStyle()) }
    private func secondaryButton(_ key: String, action: @escaping () -> Void) -> some View { Button(action: action) { Text(words.text(key)).fontWeight(.medium).foregroundStyle(secondary).padding(10) }.buttonStyle(PressStyle()) }
    private func close() {
        if panel == .update { if updates.installing { return }; updates.later() }
        if panel == .login { model.cancelLogin() }
        if panel == .error { model.error = nil }
        withAnimation(motion) { panel = nil }
    }
    private func checkFeedback() {
        Task { await feedback.poll { panel == nil && !model.busy && model.login == nil } }
    }
    private func presentUpdate() {
        guard feedback.form == nil else { return }
        if updates.offer != nil, panel == nil, !model.busy, model.login == nil, NSApp.windows.contains(where: { $0.isVisible }) { withAnimation(motion) { panel = .update } }
    }
    private func edit(_ account: SavedAccount) { name = account.name; note = account.note; withAnimation(motion) { panel = .edit(account.id) } }
    private func toggleTheme() {
        guard !themeLocked else { return }
        themeLocked = true
        withAnimation(.easeInOut(duration: reduced ? 0.1 : 0.3)) { feedback.count("ThemeToggle"); model.preferences.light.toggle() }
        DispatchQueue.main.asyncAfter(deadline: .now() + (reduced ? 0.15 : 0.4)) { themeLocked = false }
    }
    private func dayWord(_ days: Int) -> String { days % 10 == 1 && days % 100 != 11 ? "день" : (2...4).contains(days % 10) && !(12...14).contains(days % 100) ? "дня" : "дней" }
    private func expiryHint(_ account: SavedAccount) -> String {
        guard let text = account.expires, let date = parseDate(text) else { return "" }
        return (words.ru ? "До " : "Until ") + date.formatted(.dateTime.day().month(.abbreviated).locale(Locale(identifier: words.ru ? "ru_RU" : "en_US")))
    }
    private func limitTitle(_ limit: LimitWindow) -> String {
        let label = limit.seconds == 604800 ? words.text("weekly") : limit.seconds == 18000 ? words.text("fiveHour") : words.ru ? "Лимит Codex" : "Codex limit"
        return limit.feature.isEmpty ? label : limit.feature + " · " + label
    }
    private func resetHint(_ limit: LimitWindow) -> String {
        let seconds = max(0, Int(limit.reset - Date().timeIntervalSince1970))
        if seconds == 0 { return words.text("waiting") }
        let hours = seconds / 3600
        let minutes = max(1, seconds % 3600 / 60)
        return words.text("reset") + " " + (hours >= 24 ? "\(hours / 24)" + (words.ru ? " д " : "d ") + "\(hours % 24)" + (words.ru ? " ч" : "h") : hours > 0 ? "\(hours)" + (words.ru ? " ч " : "h ") + "\(minutes)" + (words.ru ? " м" : "m") : "\(minutes)" + (words.ru ? " мин" : "m"))
    }
}
