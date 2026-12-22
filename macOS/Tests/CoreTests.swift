// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import Foundation
import CryptoKit
import Security

final class MemorySecrets: SecretStore {
    var items: [String: Data] = [:]
    var denied = false
    func read(service: String, account: String) throws -> Data? {
        if denied { throw SwitchError.message("keychainError") }
        return items[service + ":" + account]
    }
    func write(_ data: Data, service: String, account: String) throws {
        if denied { throw SwitchError.message("keychainError") }
        items[service + ":" + account] = data
    }
    func delete(service: String, account: String) throws { items.removeValue(forKey: service + ":" + account) }
}

final class MemoryAuth: CurrentAuth {
    var data: Data?
    var writes = 0
    var restores = 0
    init(_ data: Data?) { self.data = data }
    func read() throws -> Data? { data }
    func snapshot() throws -> AuthSnapshot { AuthSnapshot(file: data, keychain: nil) }
    func write(_ data: Data) throws { writes += 1; self.data = data }
    func restore(_ snapshot: AuthSnapshot) throws { restores += 1; data = snapshot.file }
}

@MainActor final class FakeRuntime: CodexRuntime {
    var isRunning = true
    var failStop = false
    var failStart = false
    var started = 0
    var stopped = 0
    var afterStop: (() -> Void)?
    var afterStart: (() -> Void)?
    func running() -> Bool { isRunning }
    func stop() async throws {
        stopped += 1
        if failStop { throw SwitchError.message("stopError") }
        isRunning = false
        afterStop?()
        await Task.yield()
    }
    func start() async throws {
        started += 1
        if failStart { throw SwitchError.message("launchError") }
        isRunning = true
        afterStart?()
    }
}

struct FixtureVerifier: AuthVerifier {
    var result: Data?
    var error: String?
    func verify(_ credentials: Data) async throws -> Data {
        if let error = error { throw SwitchError.message(error) }
        return result ?? credentials
    }
}

@main struct CoreTests {
    @MainActor static func main() async throws {
        var count = 0
        func check(_ value: @autoclosure () throws -> Bool, _ label: String) throws {
            guard try value() else { throw SwitchError.message("FAIL: " + label) }
            count += 1
            print("PASS: " + label)
        }
        func rejects(_ label: String, _ body: () throws -> Void) throws {
            do { try body() } catch { count += 1; print("PASS: " + label); return }
            throw SwitchError.message("FAIL: " + label)
        }
        func auth(_ account: String, user: String = "test-user", token: String = "test-access") throws -> Data {
            let claims: [String: Any] = ["sub": user, "email": account + "@example.com", "https://api.openai.com/auth": ["chatgpt_user_id": user, "chatgpt_plan_type": "plus"]]
            let body = try JSONSerialization.data(withJSONObject: claims).base64EncodedString().replacingOccurrences(of: "+", with: "-").replacingOccurrences(of: "/", with: "_").replacingOccurrences(of: "=", with: "")
            return try JSONSerialization.data(withJSONObject: ["auth_mode": "chatgpt", "tokens": ["access_token": token, "refresh_token": "test-refresh", "account_id": account, "id_token": "test." + body + ".signature"]])
        }
        let base = FileManager.default.temporaryDirectory.appendingPathComponent("switch-tests-" + UUID().uuidString)
        try SecureFiles.directory(base)
        defer { try? FileManager.default.removeItem(at: base) }
        let a = try auth("account-a")
        let b = try auth("account-b")
        let clock = parseDate("2026-12-11T21:03:00Z")!
        func announcement(_ text: String, host: String = "x.com") throws -> ResetAnnouncement? {
            let tweet = ["id": "2131494304573215049", "at": "2026-12-11T21:00:18Z", "url": "https://" + host + "/thsottiaux/status/2131494304573215049", "text": text]
            let feed: [String: Any] = ["profile": ["handle": "thsottiaux"], "source_scope": "timeline", "stale": false, "fetched_at": "2026-12-11T21:02:00Z", "tweets": [tweet]]
            return try ResetAnnouncement.parse(JSONSerialization.data(withJSONObject: feed), now: clock)
        }
        let deadline = try announcement("Reset lands by 8pm PST.")
        try check(deadline?.label(ru: true, now: clock, zone: TimeZone(secondsFromGMT: 10800)!) == "Сегодня до 07:00", "local reset deadline")
        try check(announcement("Global reset tomorrow around 4pm PST.")?.at == parseDate("2026-12-13T00:00:00Z"), "Pacific reset tomorrow")
        try check(announcement("Reset in 30 minutes")?.at == parseDate("2026-12-11T21:30:18Z"), "relative reset")
        try check(announcement("Reset at 10pm UTC")?.kind == "at", "exact reset")
        try check(announcement("Reset at 10pm UTC", host: "invalid.example") == nil, "foreign reset link rejected")
        try check(announcement("Reset landed.") == nil && announcement("Maybe reset at 11pm UTC?") == nil && announcement("Reset at 7pm UTC") == nil, "past and speculative posts ignored")
        let instant = Date(timeIntervalSince1970: 1800000000)
        var policy = AutoPolicy()
        func sample(_ id: String, _ days: Int?, _ five: Double, _ week: Double) throws {
            let plan = id == "free" ? "free" : "plus"
            let empty = five == 100 || week == 100
            let rate: [String: Any] = [
                "allowed": !empty, "limit_reached": empty,
                "primary_window": ["used_percent": five, "limit_window_seconds": 18000, "reset_after_seconds": 1800],
                "secondary_window": ["used_percent": week, "limit_window_seconds": 604800, "reset_after_seconds": 86400]
            ]
            let extra: [String: Any] = ["rate_limit": ["primary_window": ["used_percent": 100, "limit_window_seconds": 18000]]]
            let data = try JSONSerialization.data(withJSONObject: ["rate_limit": rate, "plan_type": plan, "additional_rate_limits": [extra]])
            let expiry = days.map { ISO8601DateFormatter().string(from: instant.addingTimeInterval(Double($0) * 86400)) }
            let account = SavedAccount(id: id, name: id, email: "", plan: plan, expires: expiry)
            policy.samples[id] = AutoReading(account, try UsageParser.inspect(data, now: instant), now: instant)
        }
        func order() -> [String] { policy.ranked(Array(policy.samples.keys), current: "B", now: instant).map(\.id) }
        try sample("D", 1, 100, 0)
        try sample("E", 1, 0, 100)
        try check(order().isEmpty && policy.samples.count == 2, "both exhaustion paths exclude all accounts")
        try sample("A", 2, 70, 0)
        try sample("B", 15, 0, 0)
        try sample("C", 5, 0, 30)
        try sample("unknown", nil, 98, 0)
        try sample("free", nil, 0, 0)
        try sample("expired", -1, 0, 31)
        try check(order() == ["A", "C", "B", "expired", "unknown", "free"], "live Plus after billing date")
        try sample("expired", -1, 0, 100)
        try check(order() == ["A", "C", "B", "unknown", "free"], "subscription ranking and additional windows")
        try sample("F", 2, 10, 55)
        try check(order().first == "F", "same expiry prefers larger minimum quota")
        try sample("D", 1, 99.99, 0)
        try check(order().first == "D", "fractional quota after reset")
        try check(policy.ranked(["D"], current: "B", now: instant.addingTimeInterval(400)).isEmpty, "stale excluded")
        policy.schedule(nil, now: instant)
        policy.schedule(nil, now: instant)
        try check(policy.due.timeIntervalSince(instant) == 60, "offline backoff")
        policy.reset(initial: true, now: instant)
        let revision = policy.generation
        policy.reset(initial: false, now: instant)
        try check(!policy.ready(revision, now: instant) && !policy.initial, "manual selection cancels pending priority")
        policy.throttled = instant.addingTimeInterval(UsageThrottle("180").delay)
        try check(!policy.ready(policy.generation, now: instant.addingTimeInterval(120)), "server delay")
        policy.throttled = .distantPast
        policy.restart(now: instant)
        policy.restart(now: instant)
        try check(!policy.ready(policy.generation, now: instant), "restart circuit breaker")
        let ai = try AuthIdentity.read(a)
        let bi = try AuthIdentity.read(b)
        try check(ai.id.count == 64, "hashed account identifier")
        try check(ai.id != bi.id, "account separation")
        try check(ai.id != AuthIdentity.read(auth("account-a", user: "different-user")).id, "user separation")
        try check(ai.id == AuthIdentity.read(auth("account-a", token: "rotated-access")).id, "stable identity after token refresh")
        try rejects("malformed auth rejected") { _ = try AuthIdentity.read(Data("{}".utf8)) }
        try rejects("API-key mode rejected") { _ = try AuthIdentity.read(Data("{\"auth_mode\":\"apikey\",\"OPENAI_API_KEY\":\"test\"}".utf8)) }
        try rejects("oversize auth rejected") { _ = try AuthIdentity.read(Data(repeating: 65, count: 1_048_577)) }
        let secrets = MemorySecrets()
        let vault = try AccountVault(root: base.appendingPathComponent("vault"), secrets: secrets)
        try vault.save(a)
        try vault.save(b)
        try check(vault.accounts.count == 2, "save both accounts")
        try vault.save(a)
        try check(vault.accounts.count == 2, "save is idempotent")
        var edited = vault.accounts[0]
        edited.name = "Custom label"
        edited.note = "A private note"
        try vault.update(edited)
        try vault.save(a)
        try check(vault.accounts[0].name == edited.name && vault.accounts[0].note == edited.note, "profile edits survive refreshed credentials")
        try check(vault.load(ai.id) == a, "credential round trip")
        let metadata = try Data(contentsOf: vault.root.appendingPathComponent("accounts.json"))
        try check(!String(decoding: metadata, as: UTF8.self).contains("test-access"), "tokens absent from metadata")
        let loaded = try AccountVault(root: vault.root, secrets: secrets)
        try check(loaded.accounts.count == 2, "metadata survives restart")
        try rejects("traversal rejected") { _ = try vault.load("../../auth") }
        secrets.items["Codex Switch Accounts:" + ai.id] = b
        try rejects("credential identity mismatch rejected") { _ = try vault.load(ai.id) }
        try vault.save(a)
        try vault.backup(a)
        try check(vault.recovery() == a, "recovery is stored separately")
        let permissions = try FileManager.default.attributesOfItem(atPath: vault.root.appendingPathComponent("accounts.json").path)[.posixPermissions] as! NSNumber
        try check(permissions.intValue == 0o600, "metadata permissions 0600")
        let file = base.appendingPathComponent("atomic/item")
        try SecureFiles.write(a, to: file)
        try SecureFiles.write(b, to: file)
        try check(SecureFiles.read(file) == b, "atomic replacement")
        let link = base.appendingPathComponent("atomic/link")
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: file)
        try rejects("symlink read rejected") { _ = try SecureFiles.read(link) }
        try rejects("symlink write rejected") { try SecureFiles.write(a, to: link) }
        try check(SecureFiles.read(file) == b, "symlink target unchanged")
        let current = CodexAuth(home: base.appendingPathComponent("codex"), secrets: secrets)
        try check(current.mode() == "file", "default Codex auth store")
        try current.write(a)
        try check(current.read() == a, "file auth store")
        try SecureFiles.write(Data("cli_auth_credentials_store = \"keyring\"\n".utf8), to: current.home.appendingPathComponent("config.toml"))
        try current.write(b)
        try check(current.read() == b && !FileManager.default.fileExists(atPath: current.path.path), "keychain mode replaces file auth")
        try check(current.key.hasPrefix("cli|") && current.key.count == 20, "Codex-compatible keychain identifier")
        let keySnapshot = try current.snapshot()
        try current.write(a)
        try current.restore(keySnapshot)
        try check(current.read() == b, "keychain rollback")
        try SecureFiles.write(Data("cli_auth_credentials_store = 'auto'\n".utf8), to: current.home.appendingPathComponent("config.toml"))
        secrets.denied = true
        try rejects("keychain failure does not expose stale fallback") { _ = try current.read() }
        secrets.denied = false
        try SecureFiles.write(Data("cli_auth_credentials_store = \"ephemeral\"\n".utf8), to: current.home.appendingPathComponent("config.toml"))
        try rejects("ephemeral sign-in is not overwritten") { try current.write(a) }
        let memory = MemoryAuth(a)
        let runtime = FakeRuntime()
        let switcher = AccountSwitcher(auth: memory, vault: vault, runtime: runtime)
        do { try await switcher.select(bi.id, commit: { false }) } catch is CancellationError {}
        try check(runtime.stopped == 0 && memory.writes == 0, "disable before commit")
        runtime.isRunning = false
        do { try await switcher.select(bi.id, commit: { true }) } catch is CancellationError {}
        try check(runtime.started == 0 && memory.writes == 0, "closed Codex stays closed")
        runtime.isRunning = true
        try await switcher.select(bi.id)
        try check(memory.data == b && runtime.running(), "successful switch restarts Codex")
        try check(vault.recovery() == a, "switch preserves previous account")
        try await switcher.select(nil, restore: true)
        try check(memory.data == a, "restore previous account")
        runtime.failStart = true
        do { try await switcher.select(bi.id); throw SwitchError.message("unexpected") } catch {}
        try check(memory.data == a && memory.restores == 1, "failed start rolls auth back")
        try check(!switcher.busy, "failed switch unlocks controls")
        runtime.failStart = false
        runtime.failStop = true
        let writes = memory.writes
        do { try await switcher.select(bi.id) } catch {}
        try check(memory.writes == writes && memory.data == a, "failed stop leaves auth untouched")
        runtime.failStop = false
        runtime.afterStart = { memory.data = a }
        do { try await switcher.select(bi.id) } catch {}
        try check(memory.data == a && memory.restores == 2, "startup identity mismatch rolls back")
        runtime.afterStart = nil
        let protectedRuntime = FakeRuntime()
        let revokedSwitcher = AccountSwitcher(auth: memory, vault: vault, runtime: protectedRuntime, verifier: FixtureVerifier(error: "signInRequired"))
        do { try await revokedSwitcher.select(bi.id) } catch {}
        try check(protectedRuntime.stopped == 0 && memory.data == a, "revoked target leaves live Codex and auth untouched")
        let mismatchSwitcher = AccountSwitcher(auth: memory, vault: vault, runtime: protectedRuntime, verifier: FixtureVerifier(result: a))
        do { try await mismatchSwitcher.select(bi.id) } catch {}
        try check(protectedRuntime.stopped == 0 && memory.data == a, "verifier identity mismatch is rejected before shutdown")
        let refreshed = try auth("account-b", token: "refreshed-access")
        let verifiedSwitcher = AccountSwitcher(auth: memory, vault: vault, runtime: protectedRuntime, verifier: FixtureVerifier(result: refreshed))
        try await verifiedSwitcher.select(bi.id)
        try check(memory.data == refreshed && vault.load(bi.id) == refreshed, "refreshed target tokens are saved and used for switching")
        try check(vault.recovery() == a, "preflight keeps previous-account recovery intact")
        let activeSwitcher = AccountSwitcher(auth: memory, vault: vault, runtime: protectedRuntime, verifier: FixtureVerifier(error: "signInRequired"))
        try await activeSwitcher.select(bi.id)
        try check(memory.data == refreshed, "active account never refreshes in a second process")
        let fixture = base.appendingPathComponent("verify-fixture")
        for mode in ["valid", "revoked", "missing", "network"] {
            let response = mode == "valid" ? #"{"id":2,"result":{"authMethod":"chatgpt","authToken":"fixture"}}"# : mode == "missing" ? #"{"id":2,"result":{"authMethod":"chatgpt","authToken":null}}"# : mode == "revoked" ? #"{"id":2,"error":{"message":"refresh_token_revoked: sign in again"}}"# : #"{"id":2,"error":{"message":"connection timed out"}}"#
            let script = "#!/bin/sh\nwhile IFS= read -r line; do\n case \"$line\" in\n *initialized*) ;;\n *initialize*) printf '%s\\n' '{\"id\":1,\"result\":{}}';;\n *getAuthStatus*) printf '%s\\n' '\(response)';;\n esac\ndone\n"
            try SecureFiles.write(Data(script.utf8), to: fixture)
            try FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: fixture.path)
            let official = OfficialAuthVerifier(cli: fixture, root: vault.root)
            var result: Data?
            var failure: String?
            do { result = try await official.verify(b) } catch { failure = error.localizedDescription }
            let expected = mode == "valid" ? nil : mode == "network" ? "verifyError" : "signInRequired"
            try check(failure == expected && (mode != "valid" || result == b), "official auth protocol \(mode)")
            try check(try FileManager.default.contentsOfDirectory(atPath: vault.root.path).allSatisfy { !$0.hasPrefix("verify-") }, "temporary verification credentials removed after \(mode)")
        }
        let usage = Data("{\"plan_type\":\"plus\",\"rate_limit\":{\"primary_window\":{\"used_percent\":27,\"limit_window_seconds\":18000,\"reset_at\":2000000000},\"secondary_window\":{\"used_percent\":true}},\"additional_rate_limits\":[{\"limit_name\":\"Model\",\"rate_limit\":{\"primary_window\":{\"used_percent\":85,\"limit_window_seconds\":604800}}}]}".utf8)
        let (plan, windows, resets) = try UsageParser.parse(usage)
        try check(resets == nil, "missing reset count stays unknown")
        for count in [0, 2] {
            let (_, _, available) = try UsageParser.parse(Data("{\"rate_limit_reset_credits\":{\"available_count\":\(count)}}".utf8))
            try check(available == count, "reads available reset count")
        }
        try check(plan == "plus" && windows.count == 2 && windows[0].remaining == 73, "parse real usage shape and ignore malformed percentage")
        try check(windows[1].feature == "Model", "additional model limit")
        var old = vault.accounts[0]
        old.limits = [LimitWindow(feature: "", used: 100, seconds: 18000, reset: Date().timeIntervalSince1970 - 10)]
        var new = old
        new.limits[0].used = 0
        let events = UsageParser.events(previous: old, current: new)
        try check(events.count == 1 && events[0].1 == "fiveHour", "confirmed recovery event")
        old.notified = events.map { $0.0 }
        try check(UsageParser.events(previous: old, current: new).isEmpty, "recovery event deduplication")
        new = old
        try check(UsageParser.events(previous: old, current: new).isEmpty, "timer alone never signals recovery")
        new.plan = "free"
        try check(UsageParser.events(previous: old, current: new).contains(where: { $0.1 == "subscription" }), "confirmed subscription expiry")
        try check(ProfileClient.allowedImage(URL(string: "https://cdn.openai.com/avatar.png")!), "allowed avatar origin")
        try check(!ProfileClient.allowedImage(URL(string: "https://chatgpt.com.evil.example/avatar.png")!), "avatar host spoof blocked")
        try check(!ProfileClient.allowedImage(URL(string: "http://cdn.openai.com/avatar.png")!), "insecure avatar blocked")
        try vault.remove(bi.id)
        try check(vault.accounts.count == 1, "remove account preserves other entries")
        let keychain = KeychainStore()
        let testService = "Codex Switch CI " + UUID().uuidString
        try keychain.write(a, service: testService, account: "test")
        defer { try? keychain.delete(service: testService, account: "test") }
        try check(keychain.read(service: testService, account: "test") == a, "native macOS Keychain round trip")
        print("TOTAL \(count)")
    }
}
