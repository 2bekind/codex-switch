// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import Foundation
import CryptoKit
import Security
import Darwin

enum SwitchError: Error, LocalizedError {
    case message(String)
    var errorDescription: String? { if case let .message(text) = self { return text }; return nil }
}

struct AuthIdentity: Equatable {
    let id: String
    let email: String
    let plan: String
    let expires: String?

    static func read(_ data: Data) throws -> AuthIdentity {
        guard data.count < 1_048_576,
              let root = try JSONSerialization.jsonObject(with: data) as? [String: Any],
              (root["auth_mode"] as? String ?? "chatgpt") == "chatgpt",
              let tokens = root["tokens"] as? [String: Any],
              let access = tokens["access_token"] as? String, !access.isEmpty,
              let refresh = tokens["refresh_token"] as? String, !refresh.isEmpty,
              let idToken = tokens["id_token"] as? String,
              let account = tokens["account_id"] as? String, !account.isEmpty else {
            throw SwitchError.message("invalidAuth")
        }
        let pieces = idToken.split(separator: ".", omittingEmptySubsequences: false)
        guard pieces.count == 3 else { throw SwitchError.message("invalidAuth") }
        var body = String(pieces[1]).replacingOccurrences(of: "-", with: "+").replacingOccurrences(of: "_", with: "/")
        body += String(repeating: "=", count: (4 - body.count % 4) % 4)
        guard let bytes = Data(base64Encoded: body),
              let claims = try JSONSerialization.jsonObject(with: bytes) as? [String: Any] else {
            throw SwitchError.message("invalidAuth")
        }
        let auth = claims["https://api.openai.com/auth"] as? [String: Any] ?? [:]
        guard let user = auth["chatgpt_user_id"] as? String ?? claims["sub"] as? String, !user.isEmpty else {
            throw SwitchError.message("invalidAuth")
        }
        let id = SHA256.hash(data: Data((account + "\n" + user).utf8)).map { String(format: "%02x", $0) }.joined()
        return AuthIdentity(id: id, email: claims["email"] as? String ?? "", plan: auth["chatgpt_plan_type"] as? String ?? "free", expires: auth["chatgpt_subscription_active_until"] as? String)
    }
}

enum SecureFiles {
    static func directory(_ url: URL) throws {
        try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        let values = try url.resourceValues(forKeys: [.isSymbolicLinkKey, .isDirectoryKey])
        guard values.isSymbolicLink != true, values.isDirectory == true else { throw SwitchError.message("dataError") }
        guard chmod(url.path, 0o700) == 0 else { throw SwitchError.message("dataError") }
    }

    static func read(_ url: URL) throws -> Data? {
        if !FileManager.default.fileExists(atPath: url.path) { return nil }
        let values = try url.resourceValues(forKeys: [.isSymbolicLinkKey, .fileSizeKey, .isRegularFileKey])
        guard values.isSymbolicLink != true, values.isRegularFile == true, (values.fileSize ?? Int.max) <= 4_194_304 else { throw SwitchError.message("dataError") }
        return try Data(contentsOf: url)
    }

    static func write(_ data: Data, to url: URL) throws {
        let parent = url.deletingLastPathComponent()
        try directory(parent)
        if let values = try? url.resourceValues(forKeys: [.isSymbolicLinkKey]), values.isSymbolicLink == true { throw SwitchError.message("dataError") }
        let temporary = parent.appendingPathComponent(".write-" + UUID().uuidString)
        let fd = open(temporary.path, O_WRONLY | O_CREAT | O_EXCL | O_NOFOLLOW, 0o600)
        guard fd >= 0 else { throw SwitchError.message("dataError") }
        var closed = false
        defer { if !closed { close(fd) }; unlink(temporary.path) }
        try data.withUnsafeBytes { buffer in
            var offset = 0
            while offset < buffer.count {
                let count = Darwin.write(fd, buffer.baseAddress!.advanced(by: offset), buffer.count - offset)
                if count < 0 && errno == EINTR { continue }
                guard count > 0 else { throw SwitchError.message("dataError") }
                offset += count
            }
        }
        guard fsync(fd) == 0 else { throw SwitchError.message("dataError") }
        close(fd)
        closed = true
        guard rename(temporary.path, url.path) == 0 else { throw SwitchError.message("dataError") }
        let directoryFD = open(parent.path, O_RDONLY)
        if directoryFD >= 0 { _ = fsync(directoryFD); close(directoryFD) }
    }
}

protocol SecretStore {
    func read(service: String, account: String) throws -> Data?
    func write(_ data: Data, service: String, account: String) throws
    func delete(service: String, account: String) throws
}

struct KeychainStore: SecretStore {
    private func query(_ service: String, _ account: String) -> [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: service, kSecAttrAccount as String: account]
    }
    func read(service: String, account: String) throws -> Data? {
        var q = query(service, account)
        q[kSecReturnData as String] = true
        q[kSecMatchLimit as String] = kSecMatchLimitOne
        var result: CFTypeRef?
        let status = SecItemCopyMatching(q as CFDictionary, &result)
        if status == errSecItemNotFound { return nil }
        guard status == errSecSuccess, let data = result as? Data else { throw SwitchError.message("keychainError") }
        return data
    }
    func write(_ data: Data, service: String, account: String) throws {
        let q = query(service, account)
        let updated = SecItemUpdate(q as CFDictionary, [kSecValueData as String: data] as CFDictionary)
        if updated == errSecSuccess { return }
        guard updated == errSecItemNotFound else { throw SwitchError.message("keychainError") }
        var item = q
        item[kSecValueData as String] = data
        item[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
        guard SecItemAdd(item as CFDictionary, nil) == errSecSuccess else { throw SwitchError.message("keychainError") }
    }
    func delete(service: String, account: String) throws {
        let status = SecItemDelete(query(service, account) as CFDictionary)
        guard status == errSecSuccess || status == errSecItemNotFound else { throw SwitchError.message("keychainError") }
    }
}

struct LimitWindow: Codable, Equatable, Identifiable {
    var id: String { "\(feature):\(seconds)" }
    var feature: String
    var used: Double
    var seconds: Int
    var reset: Double
    var remaining: Double { max(0, min(100, 100 - used)) }
}

struct SavedAccount: Codable, Identifiable {
    var id: String
    var name: String
    var email: String
    var note = ""
    var plan: String
    var expires: String?
    var avatar: String?
    var limits: [LimitWindow] = []
    var checked: Date?
    var availableResets: Int?
    var notified: [String] = []
    static func isBusiness(_ plan: String) -> Bool { ["business", "team"].contains(plan.lowercased()) }
    var business: Bool { Self.isBusiness(plan) }
    var paid: Bool { business || plan.lowercased() == "plus" || plan.lowercased().hasPrefix("pro") }
    var planTitle: String { business ? "Business" : plan.lowercased().hasPrefix("pro") ? "Pro" : plan.capitalized }
    var days: Int? {
        guard paid, let text = expires, let date = parseDate(text) else { return nil }
        return max(0, Int(ceil(date.timeIntervalSinceNow / 86400)))
    }
}

func parseDate(_ text: String) -> Date? {
    let formatter = ISO8601DateFormatter()
    if let date = formatter.date(from: text) { return date }
    formatter.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
    return formatter.date(from: text)
}

final class AccountVault {
    let root: URL
    let secrets: SecretStore
    let service: String
    private(set) var accounts: [SavedAccount]

    init(root: URL, secrets: SecretStore = KeychainStore(), service: String = "Codex Switch Accounts") throws {
        self.root = root
        self.secrets = secrets
        self.service = service
        try SecureFiles.directory(root)
        if let data = try SecureFiles.read(root.appendingPathComponent("accounts.json")) {
            accounts = try JSONDecoder().decode([SavedAccount].self, from: data)
            guard Set(accounts.map(\.id)).count == accounts.count, accounts.allSatisfy({ Self.valid($0.id) }) else { throw SwitchError.message("dataError") }
        } else { accounts = [] }
    }
    static func valid(_ id: String) -> Bool { id.count == 64 && id.allSatisfy { "0123456789abcdef".contains($0) } }
    func persist() throws { try SecureFiles.write(JSONEncoder().encode(accounts), to: root.appendingPathComponent("accounts.json")) }
    @discardableResult func save(_ data: Data) throws -> SavedAccount {
        let identity = try AuthIdentity.read(data)
        try secrets.write(data, service: service, account: identity.id)
        var account = accounts.first(where: { $0.id == identity.id }) ?? SavedAccount(id: identity.id, name: identity.email.components(separatedBy: "@").first ?? "Account", email: identity.email, plan: identity.plan, expires: identity.expires)
        account.email = identity.email
        account.plan = identity.plan
        if let expires = identity.expires { account.expires = expires }
        if let index = accounts.firstIndex(where: { $0.id == account.id }) { accounts[index] = account } else { accounts.append(account) }
        try persist()
        return account
    }
    func load(_ id: String) throws -> Data {
        guard Self.valid(id), let data = try secrets.read(service: service, account: id), try AuthIdentity.read(data).id == id else { throw SwitchError.message("missingAccount") }
        return data
    }
    func update(_ account: SavedAccount) throws {
        guard let index = accounts.firstIndex(where: { $0.id == account.id }) else { throw SwitchError.message("missingAccount") }
        accounts[index] = account
        try persist()
    }
    func remove(_ id: String) throws {
        guard Self.valid(id) else { throw SwitchError.message("missingAccount") }
        let old = accounts
        accounts.removeAll { $0.id == id }
        do { try persist() } catch { accounts = old; throw error }
        try secrets.delete(service: service, account: id)
    }
    func backup(_ data: Data) throws { _ = try AuthIdentity.read(data); try secrets.write(data, service: service, account: "previous") }
    func recovery() throws -> Data? { try secrets.read(service: service, account: "previous") }
}

protocol CurrentAuth {
    func read() throws -> Data?
    func snapshot() throws -> AuthSnapshot
    func write(_ data: Data) throws
    func restore(_ snapshot: AuthSnapshot) throws
}

struct AuthSnapshot {
    let file: Data?
    let keychain: Data?
}

final class CodexAuth: CurrentAuth {
    let home: URL
    let secrets: SecretStore
    var path: URL { home.appendingPathComponent("auth.json") }
    var key: String { "cli|" + SHA256.hash(data: Data(home.resolvingSymlinksInPath().path.utf8)).prefix(8).map { String(format: "%02x", $0) }.joined() }
    init(home: URL, secrets: SecretStore = KeychainStore()) { self.home = home.resolvingSymlinksInPath(); self.secrets = secrets }
    func mode() throws -> String {
        guard let data = try SecureFiles.read(home.appendingPathComponent("config.toml")), let config = String(data: data, encoding: .utf8) else { return "file" }
        for raw in config.components(separatedBy: .newlines) {
            let line = raw.trimmingCharacters(in: .whitespaces)
            if line.hasPrefix("[") { break }
            if line.hasPrefix("cli_auth_credentials_store"), let range = line.range(of: #"^cli_auth_credentials_store\s*=\s*["'](file|keyring|auto|ephemeral)["']\s*(#.*)?$"#, options: .regularExpression) {
                let match = String(line[range])
                return ["file", "keyring", "auto", "ephemeral"].first(where: { match.contains("\"\($0)\"") || match.contains("'\($0)'") }) ?? "file"
            }
        }
        return "file"
    }
    func read() throws -> Data? {
        switch try mode() {
        case "keyring": return try secrets.read(service: "Codex Auth", account: key)
        case "auto": return try secrets.read(service: "Codex Auth", account: key) ?? SecureFiles.read(path)
        case "ephemeral": throw SwitchError.message("ephemeralAuth")
        default: return try SecureFiles.read(path)
        }
    }
    func snapshot() throws -> AuthSnapshot {
        let type = try mode()
        return AuthSnapshot(file: try SecureFiles.read(path), keychain: type == "auto" || type == "keyring" ? try secrets.read(service: "Codex Auth", account: key) : nil)
    }
    func write(_ data: Data) throws {
        _ = try AuthIdentity.read(data)
        switch try mode() {
        case "auto", "keyring":
            try secrets.write(data, service: "Codex Auth", account: key)
            if FileManager.default.fileExists(atPath: path.path) { try FileManager.default.removeItem(at: path) }
        case "ephemeral": throw SwitchError.message("ephemeralAuth")
        default: try SecureFiles.write(data, to: path)
        }
    }
    func restore(_ snapshot: AuthSnapshot) throws {
        if let file = snapshot.file { try SecureFiles.write(file, to: path) }
        else if FileManager.default.fileExists(atPath: path.path) { try FileManager.default.removeItem(at: path) }
        let type = try mode()
        if type == "auto" || type == "keyring" {
            if let data = snapshot.keychain { try secrets.write(data, service: "Codex Auth", account: key) }
            else { try secrets.delete(service: "Codex Auth", account: key) }
        }
    }
}

@MainActor protocol CodexRuntime {
    func running() -> Bool
    func stop() async throws
    func start() async throws
}

protocol AuthVerifier {
    func verify(_ credentials: Data) async throws -> Data
}

struct OfficialAuthVerifier: AuthVerifier {
    let cli: URL
    let root: URL
    func verify(_ credentials: Data) async throws -> Data {
        try await Task.detached { try Self.check(credentials, cli: cli, root: root) }.value
    }
    private static func check(_ credentials: Data, cli: URL, root: URL) throws -> Data {
        let expected = try AuthIdentity.read(credentials)
        let folder = root.appendingPathComponent("verify-" + UUID().uuidString)
        try SecureFiles.directory(folder)
        let process = Process()
        let output = Pipe()
        let input = Pipe()
        let timeout = DispatchWorkItem {
            if process.isRunning { kill(process.processIdentifier, SIGKILL) }
        }
        defer {
            timeout.cancel()
            if process.isRunning { kill(process.processIdentifier, SIGKILL); process.waitUntilExit() }
            try? FileManager.default.removeItem(at: folder)
        }
        try SecureFiles.write(credentials, to: folder.appendingPathComponent("auth.json"))
        try SecureFiles.write(Data("cli_auth_credentials_store = \"file\"\n".utf8), to: folder.appendingPathComponent("config.toml"))
        process.executableURL = cli
        process.arguments = ["-c", "cli_auth_credentials_store=\"file\"", "app-server"]
        var environment = ProcessInfo.processInfo.environment
        for key in ["OPENAI_API_KEY", "CODEX_API_KEY", "CODEX_ACCESS_TOKEN", "OPENAI_ACCESS_TOKEN", "OPENAI_IDENTITY_TOKEN_FILE", "OPENAI_IDENTITY_PROVIDER_ID"] { environment.removeValue(forKey: key) }
        environment["CODEX_HOME"] = folder.path
        process.environment = environment
        process.standardInput = input
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        try process.run()
        DispatchQueue.global().asyncAfter(deadline: .now() + 30, execute: timeout)
        func send(_ object: [String: Any]) throws {
            var data = try JSONSerialization.data(withJSONObject: object)
            data.append(10)
            try input.fileHandleForWriting.write(contentsOf: data)
        }
        try send(["id": 1, "method": "initialize", "params": ["clientInfo": ["name": "codex_switch", "version": "1.9.1"], "capabilities": ["experimentalApi": true]]])
        var buffer = Data()
        var consumed = 0
        while process.isRunning {
            let chunk = output.fileHandleForReading.availableData
            guard !chunk.isEmpty else { break }
            consumed += chunk.count
            guard consumed <= 4_194_304 else { break }
            buffer.append(chunk)
            while let end = buffer.firstIndex(of: 10) {
                let line = Data(buffer[..<end])
                buffer.removeSubrange(...end)
                guard let message = try JSONSerialization.jsonObject(with: line) as? [String: Any], let id = message["id"] as? Int else { continue }
                if id == 1 {
                    guard message["error"] == nil else { throw SwitchError.message("verifyError") }
                    try send(["method": "initialized"])
                    try send(["id": 2, "method": "getAuthStatus", "params": ["includeToken": true, "refreshToken": true]])
                }
                if id == 2 {
                    if let error = message["error"] as? [String: Any] {
                        let text = (error["message"] as? String ?? "").lowercased()
                        let revoked = ["refresh_token_revoked", "refresh_token_reused", "refresh_token_expired", "invalid_grant", "token was revoked", "sign in again", "logged out or signed in to another account"].contains { text.contains($0) }
                        throw SwitchError.message(revoked ? "signInRequired" : "verifyError")
                    }
                    guard let result = message["result"] as? [String: Any], result["authMethod"] as? String == "chatgpt", let token = result["authToken"] as? String, !token.isEmpty else { throw SwitchError.message("signInRequired") }
                    guard let verified = try SecureFiles.read(folder.appendingPathComponent("auth.json")), try AuthIdentity.read(verified).id == expected.id else { throw SwitchError.message("verifyIdentityError") }
                    return verified
                }
            }
        }
        throw SwitchError.message("verifyError")
    }
}

@MainActor final class AccountSwitcher {
    let auth: CurrentAuth
    let vault: AccountVault
    let runtime: CodexRuntime
    let verifier: AuthVerifier?
    private(set) var busy = false
    init(auth: CurrentAuth, vault: AccountVault, runtime: CodexRuntime, verifier: AuthVerifier? = nil) { self.auth = auth; self.vault = vault; self.runtime = runtime; self.verifier = verifier }
    func select(_ id: String?, restore: Bool = false, commit: (() throws -> Bool)? = nil) async throws {
        guard !busy else { throw SwitchError.message("busy") }
        busy = true
        defer { busy = false }
        var target: Data
        if restore, let data = try vault.recovery() { target = data }
        else if !restore, let id = id { target = try vault.load(id) }
        else { throw SwitchError.message("missingAccount") }
        let identity = try AuthIdentity.read(target)
        let current = try auth.read()
        if let verifier = verifier, try current.map({ try AuthIdentity.read($0).id }) != identity.id {
            target = try await verifier.verify(target)
            guard try AuthIdentity.read(target).id == identity.id else { throw SwitchError.message("verifyIdentityError") }
            try vault.save(target)
        }
        if let commit = commit {
            guard runtime.running(), try commit() else { throw CancellationError() }
        }
        if let current = try auth.read() { try vault.save(current); if !restore { try vault.backup(current) } }
        try await runtime.stop()
        guard !runtime.running() else { throw SwitchError.message("stopError") }
        let snapshot = try auth.snapshot()
        if let current = try auth.read() { try vault.save(current); if !restore { try vault.backup(current) } }
        let fresh = restore ? target : try vault.load(identity.id)
        var written = false
        do {
            guard !runtime.running() else { throw SwitchError.message("stopError") }
            written = true
            try auth.write(fresh)
            try await runtime.start()
            guard let active = try auth.read(), try AuthIdentity.read(active).id == identity.id else { throw SwitchError.message("switchError") }
            try vault.save(active)
        } catch {
            if written {
                try await runtime.stop()
                guard !runtime.running() else { throw SwitchError.message("rollbackBlocked") }
                try auth.restore(snapshot)
                try? await runtime.start()
            }
            throw error
        }
    }
}

struct UsageReport {
    let plan: String?
    let limits: [LimitWindow]
    let resets: Int?
    let main: [LimitWindow]
    let allowed: Bool?
    let reached: Bool?
}

enum UsageParser {
    static func parse(_ data: Data, now: Date = Date()) throws -> (String?, [LimitWindow], Int?) {
        let report = try inspect(data, now: now)
        return (report.plan, report.limits, report.resets)
    }
    static func inspect(_ data: Data, now: Date = Date()) throws -> UsageReport {
        guard let root = try JSONSerialization.jsonObject(with: data) as? [String: Any] else { throw SwitchError.message("networkError") }
        var result: [LimitWindow] = []
        func append(_ rate: [String: Any], _ feature: String) {
            for name in ["primary_window", "secondary_window"] {
                guard let window = rate[name] as? [String: Any], let number = window["used_percent"] as? NSNumber, CFGetTypeID(number) != CFBooleanGetTypeID(), number.doubleValue.isFinite, (0...100).contains(number.doubleValue) else { continue }
                let seconds = window["limit_window_seconds"] as? Int ?? 0
                let reset = window["reset_at"] as? Double ?? now.timeIntervalSince1970 + (window["reset_after_seconds"] as? Double ?? 0)
                result.append(LimitWindow(feature: feature, used: number.doubleValue, seconds: seconds, reset: reset))
            }
        }
        let rate = root["rate_limit"] as? [String: Any] ?? [:]
        append(rate, "")
        let count = ["primary_window", "secondary_window"].compactMap { rate[$0] }.filter { !($0 is NSNull) }.count
        let main = count == result.count ? result : []
        func flag(_ key: String) -> Bool? {
            guard let value = rate[key] as? NSNumber, CFGetTypeID(value) == CFBooleanGetTypeID() else { return nil }
            return value.boolValue
        }
        for extra in root["additional_rate_limits"] as? [[String: Any]] ?? [] {
            append(extra["rate_limit"] as? [String: Any] ?? [:], extra["limit_name"] as? String ?? extra["metered_feature"] as? String ?? "")
        }
        let credits = root["rate_limit_reset_credits"] as? [String: Any]
        var available: Int?
        if let number = credits?["available_count"] as? NSNumber, CFGetTypeID(number) != CFBooleanGetTypeID(),
           let count = Int(exactly: number.doubleValue), count >= 0, count <= Int32.max {
            available = count
        }
        return UsageReport(plan: root["plan_type"] as? String, limits: result, resets: available, main: main, allowed: flag("allowed"), reached: flag("limit_reached"))
    }
    static func events(previous: SavedAccount, current: SavedAccount, now: Date = Date()) -> [(String, String)] {
        var events: [(String, String)] = []
        for seconds in [18000, 604800] {
            guard let old = previous.limits.first(where: { $0.seconds == seconds && $0.feature.isEmpty }), let new = current.limits.first(where: { $0.seconds == seconds && $0.feature.isEmpty }), old.used > 0, new.used < 100, old.reset > 0, now.timeIntervalSince1970 - old.reset < 86400 else { continue }
            if old.used >= 100 || (now.timeIntervalSince1970 >= old.reset && (new.reset > old.reset || new.used < old.used)) {
                let id = "limit:\(seconds):\(Int(old.reset))"
                if !previous.notified.contains(id) { events.append((id, seconds == 18000 ? "fiveHour" : "weekly")) }
            }
        }
        if previous.paid && current.plan.lowercased() == "free" {
            let id = "subscription:\(previous.checked?.timeIntervalSince1970 ?? 0)"
            if !previous.notified.contains(id) { events.append((id, "subscription")) }
        }
        return events
    }
}

final class ProfileClient: NSObject, URLSessionTaskDelegate {
    private lazy var session: URLSession = {
        let config = URLSessionConfiguration.ephemeral
        config.timeoutIntervalForRequest = 15
        config.httpShouldSetCookies = false
        return URLSession(configuration: config, delegate: self, delegateQueue: nil)
    }()
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) { completionHandler(nil) }
    static func allowedImage(_ url: URL) -> Bool {
        guard url.scheme == "https", url.user == nil, url.password == nil, url.port == nil || url.port == 443, let host = url.host?.lowercased() else { return false }
        return ["chatgpt.com", "cdn.openai.com", "cdn.auth0.com"].contains(host) || [".oaiusercontent.com", ".oaistatic.com", ".blob.core.windows.net"].contains(where: { host.hasSuffix($0) })
    }
    private func request(_ url: URL, auth: Data, authorize: Bool = true) throws -> URLRequest {
        let root = try JSONSerialization.jsonObject(with: auth) as? [String: Any] ?? [:]
        let tokens = root["tokens"] as? [String: Any] ?? [:]
        var request = URLRequest(url: url)
        request.setValue("codex-cli", forHTTPHeaderField: "User-Agent")
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        if authorize {
            request.setValue("Bearer " + (tokens["access_token"] as? String ?? ""), forHTTPHeaderField: "Authorization")
            request.setValue(tokens["account_id"] as? String ?? "", forHTTPHeaderField: "ChatGPT-Account-Id")
        }
        return request
    }
    private func get(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
        let (bytes, response) = try await session.bytes(for: request)
        guard let response = response as? HTTPURLResponse, response.expectedContentLength <= 2_097_152 else { throw SwitchError.message("networkError") }
        var data = Data()
        for try await byte in bytes { guard data.count < 2_097_152 else { throw SwitchError.message("networkError") }; data.append(byte) }
        return (data, response)
    }
    func resetAnnouncement() async throws -> ResetAnnouncement? {
        let request = URLRequest(url: URL(string: "https://codex-reset.com/api/feed")!, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 12)
        let (data, response) = try await get(request)
        guard response.statusCode == 200 else { throw SwitchError.message("networkError") }
        return try ResetAnnouncement.parse(data)
    }
    func usage(_ auth: Data) async throws -> UsageReport {
        let (data, response) = try await get(request(URL(string: "https://chatgpt.com/backend-api/wham/usage")!, auth: auth))
        let retry = response.value(forHTTPHeaderField: "Retry-After")
        if response.statusCode == 429 || (response.statusCode != 200 && retry != nil) { throw UsageThrottle(retry) }
        guard response.statusCode == 200 else { throw SwitchError.message(response.statusCode == 401 ? "loginAgain" : "networkError") }
        return try UsageParser.inspect(data)
    }
    func avatar(_ auth: Data) async throws -> Data? {
        let (data, response) = try await get(request(URL(string: "https://chatgpt.com/backend-api/wham/profiles/me")!, auth: auth))
        guard response.statusCode == 200, let root = try JSONSerialization.jsonObject(with: data) as? [String: Any], let profile = root["profile"] as? [String: Any], let text = profile["profile_picture_url"] as? String, var url = URL(string: text) else { return nil }
        for _ in 0..<4 {
            guard Self.allowedImage(url) else { return nil }
            let (image, response) = try await get(request(url, auth: auth, authorize: url.host == "chatgpt.com" && url.path.hasPrefix("/backend-api/")))
            if (300..<400).contains(response.statusCode), let location = response.value(forHTTPHeaderField: "Location"), let next = URL(string: location, relativeTo: url)?.absoluteURL { url = next; continue }
            guard response.statusCode == 200 else { return nil }
            return image
        }
        return nil
    }
}
