// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import AppKit
import Foundation
import ServiceManagement
import UserNotifications
import Darwin

@MainActor final class MacRuntime: CodexRuntime {
    var application: URL? {
        if let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: "com.openai.codex") { return url }
        return ["/Applications/Codex.app", "/Applications/ChatGPT.app", FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Applications/Codex.app").path, FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Applications/ChatGPT.app").path].map { URL(fileURLWithPath: $0) }.first { Bundle(url: $0)?.bundleIdentifier == "com.openai.codex" }
    }
    var cli: URL? {
        guard let app = application else { return nil }
        return ["Contents/Resources/codex-cli/CodexCLI.app/Contents/MacOS/codex", "Contents/Resources/codex-cli/bin/codex", "Contents/Resources/codex", "Contents/Resources/codex-cli/codex"].map { app.appendingPathComponent($0) }.first { FileManager.default.isExecutableFile(atPath: $0.path) }
    }
    private func apps() -> [NSRunningApplication] {
        NSWorkspace.shared.runningApplications.filter { app in
            if app.bundleIdentifier == "com.openai.codex" { return true }
            guard let target = application, let url = app.bundleURL else { return false }
            return url.standardizedFileURL == target.standardizedFileURL
        }
    }
    private func processRows() throws -> [(pid_t, pid_t, String)] {
        let process = Process()
        let pipe = Pipe()
        process.executableURL = URL(fileURLWithPath: "/bin/ps")
        process.arguments = ["-axo", "pid=,ppid=,comm="]
        process.standardOutput = pipe
        process.standardError = FileHandle.nullDevice
        try process.run()
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        guard process.terminationStatus == 0, let text = String(data: data, encoding: .utf8) else { throw SwitchError.message("stopError") }
        return text.split(separator: "\n").compactMap { line in
            let parts = line.split(maxSplits: 2, whereSeparator: { $0 == " " || $0 == "\t" })
            guard parts.count == 3, let pid = pid_t(parts[0]), let parent = pid_t(parts[1]) else { return nil }
            return (pid, parent, String(parts[2]))
        }
    }
    func running() -> Bool { !apps().isEmpty }
    func stop() async throws {
        let runningApps = apps()
        let rows = try processRows()
        var descendants = Set(runningApps.map(\.processIdentifier))
        for _ in 0..<12 {
            let prior = descendants.count
            for (pid, parent, _) in rows where descendants.contains(parent) { descendants.insert(pid) }
            if descendants.count == prior { break }
        }
        let root = application?.path ?? ""
        let backends = rows.filter { pid, _, path in
            !root.isEmpty && path.hasPrefix(root + "/Contents/") && (descendants.contains(pid) || path == cli?.path)
        }
        for app in runningApps { app.terminate() }
        for _ in 0..<16 {
            if !running() { break }
            try await Task.sleep(nanoseconds: 125_000_000)
        }
        for app in apps() { app.forceTerminate() }
        for (pid, _, path) in backends where pid != getpid() {
            if try processRows().contains(where: { $0.0 == pid && $0.2 == path }) { kill(pid, SIGTERM) }
        }
        for _ in 0..<16 {
            let current = try processRows()
            if !running() && !backends.contains(where: { entry in current.contains(where: { $0.0 == entry.0 && $0.2 == entry.2 }) }) { return }
            try await Task.sleep(nanoseconds: 125_000_000)
        }
        for (pid, _, path) in backends where pid != getpid() {
            if try processRows().contains(where: { $0.0 == pid && $0.2 == path }) { kill(pid, SIGKILL) }
        }
        try await Task.sleep(nanoseconds: 250_000_000)
        let remaining = try processRows()
        guard !running(), !backends.contains(where: { entry in remaining.contains(where: { $0.0 == entry.0 && $0.2 == entry.2 }) }) else { throw SwitchError.message("stopError") }
    }
    func start() async throws {
        guard let app = application else { throw SwitchError.message("codexMissing") }
        let config = NSWorkspace.OpenConfiguration()
        config.activates = true
        try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Void, Error>) in
            NSWorkspace.shared.openApplication(at: app, configuration: config) { _, error in
                if let error = error { continuation.resume(throwing: error) }
                else { continuation.resume() }
            }
        }
        for _ in 0..<80 {
            if running() { return }
            try await Task.sleep(nanoseconds: 125_000_000)
        }
        throw SwitchError.message("launchError")
    }
}

@MainActor final class LoginSession {
    private var process: Process?
    private var folder: URL?
    private var completed = false
    private var opened = false
    private var pending = Data()
    func start(cli: URL, root: URL, done: @escaping (Result<Data, Error>) -> Void) throws {
        guard process == nil else { throw SwitchError.message("busy") }
        let temp = root.appendingPathComponent("login-" + UUID().uuidString)
        try SecureFiles.directory(temp)
        folder = temp
        let child = Process()
        child.executableURL = cli
        child.arguments = ["-c", "cli_auth_credentials_store=\"file\"", "login"]
        var environment = ProcessInfo.processInfo.environment
        for key in ["OPENAI_API_KEY", "CODEX_API_KEY", "CODEX_ACCESS_TOKEN", "OPENAI_ACCESS_TOKEN", "OPENAI_IDENTITY_TOKEN_FILE", "OPENAI_IDENTITY_PROVIDER_ID"] { environment.removeValue(forKey: key) }
        environment["CODEX_HOME"] = temp.path
        child.environment = environment
        let output = Pipe()
        child.standardOutput = output
        child.standardError = output
        child.standardInput = FileHandle.nullDevice
        output.fileHandleForReading.readabilityHandler = { [weak self] handle in
            let bytes = handle.availableData
            guard !bytes.isEmpty else { handle.readabilityHandler = nil; return }
            guard let owner = self else { return }
            Task { @MainActor in
                owner.pending.append(bytes)
                if owner.pending.count > 16384 { owner.pending = Data(owner.pending.suffix(8192)) }
                guard !owner.opened, let text = String(data: owner.pending, encoding: .utf8), let range = text.range(of: #"https://auth\.openai\.com/[^\s\u001b]+"#, options: .regularExpression), let url = URL(string: String(text[range]).trimmingCharacters(in: CharacterSet(charactersIn: ").\""))), url.scheme == "https", url.host == "auth.openai.com", url.user == nil else { return }
                owner.opened = true
                NSWorkspace.shared.open(url)
            }
        }
        child.terminationHandler = { [weak self] process in
            output.fileHandleForReading.readabilityHandler = nil
            guard let owner = self else { return }
            Task { @MainActor in
                if owner.completed { owner.cleanup(); return }
                owner.completed = true
                defer { owner.cleanup() }
                do {
                    guard process.terminationStatus == 0, let data = try SecureFiles.read(temp.appendingPathComponent("auth.json")) else { throw SwitchError.message("loginError") }
                    _ = try AuthIdentity.read(data)
                    done(.success(data))
                } catch { done(.failure(error)) }
            }
        }
        process = child
        do { try child.run() } catch { completed = true; cleanup(); throw error }
        Task { @MainActor [weak self] in
            try? await Task.sleep(nanoseconds: 300_000_000_000)
            if let self = self, !self.completed { self.cancel(); done(.failure(SwitchError.message("loginTimeout"))) }
        }
    }
    func cancel() {
        completed = true
        if let child = process, child.isRunning { child.terminate() }
        else { cleanup() }
    }
    private func cleanup() {
        if let folder = folder { try? FileManager.default.removeItem(at: folder) }
        process = nil
        folder = nil
    }
}

struct Preferences {
    var language: String = Locale.preferredLanguages.first?.hasPrefix("ru") == true ? "ru" : "en"
    var light = false
    var autoSwitch = false
    var autoWarned = false
    var hidden = false
    var resetNews = true
    var notifications = true
    var fiveHour = true
    var weekly = true
    var subscription = true
    init(defaults: UserDefaults = .standard) {
        if let lang = defaults.string(forKey: "language"), ["ru", "en"].contains(lang) { language = lang }
        light = defaults.bool(forKey: "light")
        autoSwitch = defaults.bool(forKey: "autoSwitch")
        autoWarned = defaults.bool(forKey: "autoWarned")
        hidden = defaults.bool(forKey: "hidden")
        for key in ["resetNews", "notifications", "fiveHour", "weekly", "subscription"] { defaults.register(defaults: [key: true]) }
        resetNews = defaults.bool(forKey: "resetNews")
        notifications = defaults.bool(forKey: "notifications")
        fiveHour = defaults.bool(forKey: "fiveHour")
        weekly = defaults.bool(forKey: "weekly")
        subscription = defaults.bool(forKey: "subscription")
    }
    func save() {
        let values: [String: Any] = ["resetNews": resetNews, "autoSwitch": autoSwitch, "autoWarned": autoWarned, "language": language, "light": light, "hidden": hidden, "notifications": notifications, "fiveHour": fiveHour, "weekly": weekly, "subscription": subscription]
        for (key, value) in values { UserDefaults.standard.set(value, forKey: key) }
    }
    func permits(_ type: String) -> Bool { notifications && (type == "fiveHour" ? fiveHour : type == "weekly" ? weekly : subscription) }
}

@MainActor final class AppModel: ObservableObject {
    let updates = MacAppUpdates()
    @Published var accounts: [SavedAccount] = []
    @Published var active: String?
    @Published var busy = false
    @Published var refreshing = false
    @Published var preferences = Preferences()
    @Published var startup = SMAppService.mainApp.status == .enabled
    @Published var error: String?
    @Published var login: LoginSession?
    @Published var needsRefresh: Set<String> = []
    let runtime = MacRuntime()
    let client = ProfileClient()
    let root: URL
    let auth: CodexAuth
    private var vault: AccountVault?
    private var switcher: AccountSwitcher?
    private var timer: Timer?
    init() {
        root = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Codex Switch")
        let home = ProcessInfo.processInfo.environment["CODEX_HOME"].map { URL(fileURLWithPath: $0) } ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".codex")
        auth = CodexAuth(home: home)
    }
    @Published var announcement: ResetAnnouncement?
    private var feedTimer: Timer?
    private var nextFeed = Date.distantPast
    private var lastFeed = Date.distantPast
    private var feedBusy = false
    private var feedDelay: TimeInterval = 300
    private var cachedReset: ResetAnnouncement?
    private var sendingReset = false

    func hideReset() {
        if let item = announcement { UserDefaults.standard.set(item.hideKey(Date()), forKey: "hiddenReset") }
        announcement = nil
    }
    func configureFeed() {
        feedTimer?.invalidate()
        feedTimer = nil
        nextFeed = .distantPast
        guard preferences.resetNews else { cachedReset = nil; announcement = nil; return }
        checkFeed()
        feedTimer = Timer.scheduledTimer(withTimeInterval: 30, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.checkFeed() }
        }
    }
    private func checkFeed() {
        let now = Date()
        if let item = cachedReset, item.at > now, now.timeIntervalSince(lastFeed) < 1800,
           item.hideKey(now) != UserDefaults.standard.string(forKey: "hiddenReset") {
            announcement = item
        } else if announcement != nil { announcement = nil }
        guard !feedBusy, preferences.resetNews, now >= nextFeed else { return }
        feedBusy = true
        Task {
            defer { feedBusy = false }
            do {
                let item = try await client.resetAnnouncement()
                guard preferences.resetNews else { return }
                cachedReset = item
                lastFeed = Date()
                feedDelay = 300
                nextFeed = lastFeed.addingTimeInterval(feedDelay)
                checkFeed()
                guard let visible = announcement, preferences.notifications, !sendingReset,
                      UserDefaults.standard.string(forKey: "sentReset") != visible.key else { return }
                sendingReset = true
                defer { sendingReset = false }
                let ru = preferences.language == "ru"
                let content = UNMutableNotificationContent()
                content.title = ru ? "Сброс лимитов Codex" : "Codex limit reset"
                content.body = visible.label(ru: ru, now: Date()) + " · @thsottiaux"
                let request = UNNotificationRequest(identifier: "tibo:" + visible.id, content: content, trigger: nil)
                try await UNUserNotificationCenter.current().add(request)
                UserDefaults.standard.set(visible.key, forKey: "sentReset")
            } catch {
                feedDelay = min(1800, feedDelay * 2)
                nextFeed = Date().addingTimeInterval(feedDelay)
            }
        }
    }
    func begin() {
        updates.start()
        do {
            let store = try AccountVault(root: root)
            vault = store
            if let cli = runtime.cli { switcher = AccountSwitcher(auth: auth, vault: store, runtime: runtime, verifier: OfficialAuthVerifier(cli: cli, root: root)) }
            try sync()
            requestNotifications()
            configureFeed()
            if preferences.autoSwitch { startMonitor() }
            Task { await refresh() }
            timer = Timer.scheduledTimer(withTimeInterval: 300, repeats: true) { [weak self] _ in
                guard let owner = self else { return }
                Task { @MainActor in await owner.refresh(periodic: true) }
            }
        } catch { self.error = error.localizedDescription }
    }
    func sync() throws {
        guard let vault = vault else { return }
        if let data = try auth.read() { active = try vault.save(data).id }
        else { active = nil }
        accounts = vault.accounts
    }
    func save(_ account: SavedAccount) { do { try vault?.update(account); accounts = vault?.accounts ?? accounts } catch { self.error = error.localizedDescription } }
    func remove(_ id: String) { guard !committing && !(busy && preferences.autoSwitch) else { return }; do { try vault?.remove(id); accounts = vault?.accounts ?? accounts } catch { self.error = error.localizedDescription } }
    func select(_ account: SavedAccount) async {
        guard !busy, let switcher = switcher else { return }
        cancelAuto()
        busy = true
        defer { busy = false }
        do {
            if active == account.id { try await runtime.start() }
            else { try await switcher.select(account.id) }
            try sync()
            await refresh()
        } catch { self.error = error.localizedDescription; try? sync() }
    }
    func restore() async {
        guard !busy, let switcher = switcher else { return }
        cancelAuto()
        busy = true
        defer { busy = false }
        do { try await switcher.select(nil, restore: true); try sync(); await refresh() } catch { self.error = error.localizedDescription; try? sync() }
    }
    func add() {
        guard !busy, login == nil else { return }
        cancelAuto()
        guard vault != nil, let cli = runtime.cli else { error = "codexMissing"; return }
        do {
            try sync()
            let session = LoginSession()
            login = session
            try session.start(cli: cli, root: root) { [weak self] result in
                guard let self = self else { return }
                self.login = nil
                switch result {
                case .success(let data):
                    do { try self.vault?.save(data); self.accounts = self.vault?.accounts ?? []; Task { await self.refresh() } }
                    catch { self.error = error.localizedDescription }
                case .failure(let error): self.error = error.localizedDescription
                }
            }
        } catch { login = nil; self.error = error.localizedDescription }
    }
    func cancelLogin() { login?.cancel(); login = nil }
    var autoPaused = false
    private var policy = AutoPolicy()
    private var autoTimer: Timer?
    private var monitorTask: Task<Void, Never>?
    private var enabling: Task<Void, Never>?
    private var refreshOnEnable = false
    private var periodicRefresh = false
    private var refreshQueued = false
    private var observed: String?
    private var blocked: String?
    private var committing = false

    private func startMonitor() {
        autoTimer?.invalidate()
        autoTimer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.tick() }
        }
    }

    private func cancelAuto() {
        policy.reset(initial: false)
        if !committing { monitorTask?.cancel() }
        enabling?.cancel()
        refreshQueued = false
        refreshOnEnable = false
        blocked = nil
    }

    func setAuto(_ enabled: Bool) {
        cancelAuto()
        preferences.autoSwitch = enabled
        preferences.autoWarned = preferences.autoWarned || enabled
        preferences.save()
        autoTimer?.invalidate()
        autoTimer = nil
        guard enabled else { return }
        policy.reset(initial: true)
        observed = active
        refreshOnEnable = true
        startMonitor()
        tick()
    }

    private func apply(_ account: inout SavedAccount, previous: SavedAccount, data: Data, report: UsageReport) throws {
        let identity = try AuthIdentity.read(data)
        let (plan, limits, availableResets) = (report.plan, report.limits, report.resets)
        if SavedAccount.isBusiness(identity.plan), plan == nil || plan?.lowercased() == "free" {
            account.plan = identity.plan
        } else if let plan = plan {
            account.plan = plan
        }
        if account.business { account.expires = SavedAccount.isBusiness(identity.plan) ? identity.expires : nil }
        account.limits = limits
        account.availableResets = availableResets
        account.checked = Date()
        let events = UsageParser.events(previous: previous, current: account)
        for (id, type) in events {
            account.notified.append(id)
            if preferences.permits(type) { notify(account: previous, type: type, id: previous.id + ":" + id) }
        }
        account.notified = Array(account.notified.suffix(64))
        if preferences.autoSwitch { policy.samples[account.id] = AutoReading(account, report) }
    }

    private func probe(_ id: String, vault: AccountVault) async -> AutoReading? {
        policy.samples[id] = nil
        do {
            let data: Data
            if id == active, let live = try auth.read() {
                guard try AuthIdentity.read(live).id == id else { return nil }
                data = live
            } else { data = try vault.load(id) }
            let report = try await client.usage(data)
            guard !Task.isCancelled, canMonitor, let previous = vault.accounts.first(where: { $0.id == id }) else { return nil }
            var account = previous
            try apply(&account, previous: previous, data: data, report: report)
            try vault.update(account)
            accounts = vault.accounts
            needsRefresh.remove(id)
            return policy.samples[id]
        } catch let retry as UsageThrottle { policy.throttled = Date().addingTimeInterval(retry.delay) }
        catch { if !Task.isCancelled { needsRefresh.insert(id) } }
        return nil
    }

    private var canMonitor: Bool {
        preferences.autoSwitch && !busy && login == nil && !autoPaused && !updates.downloading && !updates.installing && Date() >= policy.throttled
    }

    private func tick() {
        guard canMonitor, monitorTask == nil else { return }
        if refreshing && (!periodicRefresh || refreshOnEnable) { return }
        if refreshQueued && !refreshing {
            refreshQueued = false
            Task { await refresh(periodic: true) }
            return
        }
        guard Date() >= policy.due else { return }
        if refreshOnEnable {
            refreshOnEnable = false
            enabling = Task {
                guard !Task.isCancelled else { return }
                await refresh()
            }
            return
        }
        monitorTask = Task {
            defer { monitorTask = nil }
            do { try await monitor() }
            catch { if !Task.isCancelled { policy.schedule(nil) } }
        }
    }

    private func currentID() throws -> String? {
        try auth.read().map { try AuthIdentity.read($0).id }
    }

    private func monitor() async throws {
        guard !Task.isCancelled, canMonitor, let vault = vault, let switcher = switcher else { return }
        let revision = policy.generation
        let actual = try currentID()
        if actual != active { try sync() }
        if observed != nil && observed != actual { cancelAuto(); observed = actual; return }
        observed = actual
        guard let id = actual, let source = accounts.first(where: { $0.id == id }) else { policy.schedule(nil); return }
        let reading: AutoReading?
        if let value = policy.samples[id], value.fresh(Date()), Date().timeIntervalSince(value.checked) <= 4 { reading = value }
        else { reading = await probe(id, vault: vault) }
        guard canMonitor, revision == policy.generation, try currentID() == id else { return }
        policy.schedule(reading)
        guard let usage = reading else { return }
        if usage.exhausted { policy.initial = false }
        if !usage.exhausted {
            policy.notified = false
            blocked = nil
            if !policy.initial { return }
        }
        guard blocked != id, policy.ready(revision), runtime.running() else { return }
        let ids = accounts.map(\.id)
        for sample in policy.ranked(ids, current: id) {
            if sample.id == id { policy.initial = false; return }
            guard let target = accounts.first(where: { $0.id == sample.id }) else { continue }
            let candidate = await probe(target.id, vault: vault)
            guard canMonitor, policy.ready(revision), try currentID() == id, runtime.running() else { return }
            guard let fresh = candidate, !fresh.exhausted, fresh.expiry > Date() else { continue }
            if !usage.exhausted && policy.ranked(ids, current: id).first?.id != target.id { continue }
            busy = true
            defer { committing = false; busy = false; try? sync() }
            do {
                try await switcher.select(target.id, commit: { [self] in
                    let now = Date()
                    guard preferences.autoSwitch, policy.ready(revision), try currentID() == id,
                          usage.fresh(now), now.timeIntervalSince(usage.checked) <= 60,
                          fresh.fresh(now), now.timeIntervalSince(fresh.checked) <= 60, fresh.expiry > now else { return false }
                    committing = true
                    policy.restart()
                    return true
                })
                observed = target.id
                policy.notified = false
                autoNotice(from: usage.exhausted ? source.name : nil, to: target.name)
                return
            } catch SwitchError.message("signInRequired") { policy.samples[target.id] = nil }
            catch { if committing { blocked = id }; return }
        }
        if usage.exhausted && !policy.notified && ids.allSatisfy({ policy.samples[$0]?.fresh(Date()) == true }) {
            policy.notified = true
            autoNotice(from: nil, to: nil)
        }
    }

    private func autoNotice(from: String?, to: String?) {
        guard preferences.notifications else { return }
        let ru = preferences.language == "ru"
        let content = UNMutableNotificationContent()
        if let target = to {
            content.title = ru ? "Аккаунт автоматически изменён" : "Account switched automatically"
            let reason = from.map { ru ? "Лимит на аккаунте \($0) закончился. " : "\($0) reached a usage limit. " } ?? ""
            content.body = reason + (ru ? "Выполнен вход в \(target)." : "Signed in to \(target).")
        } else {
            content.title = ru ? "Нет доступных аккаунтов" : "No accounts available"
            content.body = ru ? "Автосмена продолжит работу после восстановления лимитов." : "Auto-switch will resume when limits reset."
        }
        UNUserNotificationCenter.current().add(UNNotificationRequest(identifier: "auto:" + content.title, content: content, trigger: nil))
    }

    func refresh(periodic: Bool = false) async {
        if preferences.autoSwitch && periodic && (monitorTask != nil || busy || Date() < policy.throttled) {
            refreshQueued = true
            return
        }
        guard !refreshing, !busy, monitorTask == nil, let vault = vault else { return }
        periodicRefresh = periodic
        refreshing = true
        defer { refreshing = false; tick() }
        do { try sync() } catch { self.error = error.localizedDescription; return }
        let list = preferences.autoSwitch ? vault.accounts.sorted { $0.id != active && $1.id == active } : vault.accounts
        for previous in list {
            guard !Task.isCancelled, !busy, !preferences.autoSwitch || Date() >= policy.throttled else { break }
            if periodic && preferences.autoSwitch && previous.id == active { continue }
            do {
                let data = try vault.load(previous.id)
                let report = try await client.usage(data)
                guard !Task.isCancelled, !busy else { break }
                guard var account = vault.accounts.first(where: { $0.id == previous.id }) else { continue }
                try apply(&account, previous: previous, data: data, report: report)
                if preferences.autoSwitch, let value = policy.samples[account.id] {
                    if account.id == active && value.exhausted && !policy.notified { policy.due = Date() }
                    if !value.exhausted && policy.notified { policy.due = Date() }
                }
                if !(preferences.autoSwitch && account.id == active && policy.samples[account.id]?.exhausted == true), account.avatar == nil, let imageData = try? await client.avatar(data), let image = NSImage(data: imageData), image.size.width <= 4096, image.size.height <= 4096, let tiff = image.tiffRepresentation, let png = NSBitmapImageRep(data: tiff)?.representation(using: .png, properties: [:]) {
                    let path = root.appendingPathComponent("avatars/" + account.id + ".png")
                    try SecureFiles.write(png, to: path)
                    account.avatar = path.lastPathComponent
                }
                guard !Task.isCancelled, !busy, let latest = vault.accounts.first(where: { $0.id == account.id }) else { continue }
                account.name = latest.name
                account.note = latest.note
                try vault.update(account)
                accounts = vault.accounts
                needsRefresh.remove(account.id)
            } catch let retry as UsageThrottle {
                policy.samples[previous.id] = nil
                policy.throttled = Date().addingTimeInterval(retry.delay)
                needsRefresh.insert(previous.id)
            } catch { if Task.isCancelled { break }; policy.samples[previous.id] = nil; needsRefresh.insert(previous.id) }
        }
    }
    func updatePreferences() { preferences.save() }
    func setStartup(_ value: Bool) {
        do {
            if value { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
            startup = SMAppService.mainApp.status == .enabled
            if value && !startup { SMAppService.openSystemSettingsLoginItems() }
        } catch { self.error = "startupError" }
    }
    func requestNotifications() {
        guard preferences.notifications else { return }
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { _, _ in }
    }
    func notify(account: SavedAccount, type: String, id: String) {
        let content = UNMutableNotificationContent()
        content.title = "Codex Switch"
        let ru = preferences.language == "ru"
        if type == "subscription" { content.body = ru ? "Ваша подписка \(account.planTitle) на аккаунте \(account.name) истекла" : "Your \(account.planTitle) subscription on \(account.name) has expired" }
        else {
            let label = type == "fiveHour" ? (ru ? "5 часовой" : "five-hour") : (ru ? "недельный" : "weekly")
            content.body = ru ? "Ваш \(label) лимит на аккаунте \(account.name) был восстановлен" : "Your \(label) limit on \(account.name) has reset"
        }
        UNUserNotificationCenter.current().add(UNNotificationRequest(identifier: id, content: content, trigger: nil))
    }
    func avatar(_ account: SavedAccount) -> NSImage? {
        guard let name = account.avatar, name == URL(fileURLWithPath: name).lastPathComponent else { return nil }
        return NSImage(contentsOf: root.appendingPathComponent("avatars").appendingPathComponent(name))
    }
}
