// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import Foundation
import CryptoKit

struct AppVersion: Comparable, Equatable {
    let parts: [Int]
    init?(_ text: String) {
        let value = text.hasPrefix("v") ? String(text.dropFirst()) : text
        let values = value.split(separator: ".", omittingEmptySubsequences: false)
        guard (3...4).contains(values.count), values.allSatisfy({ !$0.isEmpty && $0.count <= 5 && $0.allSatisfy({ $0.isASCII && $0.isNumber }) }), values.allSatisfy({ Int($0) != nil }) else { return nil }
        parts = values.map { Int($0)! } + Array(repeating: 0, count: 4 - values.count)
    }
    static func < (lhs: Self, rhs: Self) -> Bool { lhs.parts.lexicographicallyPrecedes(rhs.parts) }
}

struct MacUpdatePackage: Codable, Equatable {
    let version: String
    let url: URL
    let digest: String
    let size: Int64
}

enum MacUpdatePolicy {
    static let endpoint = URL(string: "https://api.github.com/repos/2bekind/codex-switch/releases/latest")!
    static let maximumSize: Int64 = 134217728
    static var current: String { Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "1.15.0" }
    struct Release: Decodable {
        let tag_name: String
        let draft: Bool
        let prerelease: Bool
        let assets: [Asset]
    }
    struct Asset: Decodable {
        let name: String
        let browser_download_url: String
        let digest: String?
        let size: Int64
        let state: String
    }
    static func trusted(_ url: URL) -> Bool {
        url.scheme == "https" && (url.port == nil || url.port == 443) && url.user == nil && url.password == nil && ["api.github.com", "github.com", "release-assets.githubusercontent.com", "objects.githubusercontent.com"].contains(url.host ?? "")
    }
    static func select(_ data: Data, current: String = current) throws -> MacUpdatePackage? {
        let release = try JSONDecoder().decode(Release.self, from: data)
        guard !release.draft, !release.prerelease, let version = AppVersion(release.tag_name), let installed = AppVersion(current), version > installed else { return nil }
        let assets = release.assets.filter { $0.name == "Codex.Switch.macOS.zip" }
        guard assets.count == 1, let asset = assets.first, asset.state == "uploaded", (1024...maximumSize).contains(asset.size), let digest = asset.digest, digest.range(of: "^sha256:[a-fA-F0-9]{64}$", options: .regularExpression) != nil else { return nil }
        let url = "https://github.com/2bekind/codex-switch/releases/download/\(release.tag_name)/Codex.Switch.macOS.zip"
        guard asset.browser_download_url == url, let address = URL(string: url) else { return nil }
        return MacUpdatePackage(version: release.tag_name.hasPrefix("v") ? String(release.tag_name.dropFirst()) : release.tag_name, url: address, digest: String(digest.dropFirst(7)).lowercased(), size: asset.size)
    }
    static func verify(_ url: URL, package: MacUpdatePackage) throws {
        let data = try Data(contentsOf: url, options: .mappedIfSafe)
        guard data.count == package.size, SHA256.hash(data: data).map({ String(format: "%02x", $0) }).joined() == package.digest else { throw CocoaError(.fileReadCorruptFile) }
    }
    static func validateArchive(_ data: Data) throws {
        func word(_ offset: Int, _ width: Int) throws -> Int {
            guard offset >= 0, offset + width <= data.count else { throw CocoaError(.fileReadCorruptFile) }
            return (0..<width).reduce(0) { $0 | (Int(data[offset + $1]) << ($1 * 8)) }
        }
        guard data.count >= 22 else { throw CocoaError(.fileReadCorruptFile) }
        guard let end = stride(from: data.count - 22, through: max(0, data.count - 65557), by: -1).first(where: { index in
            guard (try? word(index, 4)) == 0x06054b50, let comment = try? word(index + 20, 2) else { return false }
            return index + 22 + comment == data.count
        }) else {
            throw CocoaError(.fileReadCorruptFile)
        }
        let count = try word(end + 10, 2)
        var offset = try word(end + 16, 4)
        var expanded = 0
        guard count > 0, count < 4096 else { throw CocoaError(.fileReadCorruptFile) }
        for _ in 0..<count {
            guard try word(offset, 4) == 0x02014b50 else { throw CocoaError(.fileReadCorruptFile) }
            let length = try word(offset + 28, 2)
            let extra = try word(offset + 30, 2)
            let comment = try word(offset + 32, 2)
            let mode = try word(offset + 38, 4) >> 16
            expanded += try word(offset + 24, 4)
            guard offset + 46 + length <= data.count, mode & 0xf000 != 0xa000, expanded <= 536870912 else { throw CocoaError(.fileReadCorruptFile) }
            guard let name = String(data: data.subdata(in: (offset + 46)..<(offset + 46 + length)), encoding: .utf8), !name.contains("\\"), !name.contains("\0"), !name.hasPrefix("/"), !name.split(separator: "/").contains(".."), name.hasPrefix("Codex Switch.app/") || name.hasPrefix("__MACOSX/") else { throw CocoaError(.fileReadCorruptFile) }
            offset += 46 + length + extra + comment
        }
        guard offset <= end else { throw CocoaError(.fileReadCorruptFile) }
    }
}

final class MacUpdateClient: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(request.url.map(MacUpdatePolicy.trusted) == true ? request : nil)
    }
    func read(_ url: URL, limit: Int64, destination: URL? = nil, progress: ((Double) -> Void)? = nil) async throws -> Data {
        guard MacUpdatePolicy.trusted(url) else { throw CocoaError(.fileReadUnsupportedScheme) }
        let config = URLSessionConfiguration.ephemeral
        config.httpShouldSetCookies = false
        config.timeoutIntervalForRequest = 25
        config.timeoutIntervalForResource = 300
        let session = URLSession(configuration: config)
        defer { session.invalidateAndCancel() }
        var request = URLRequest(url: url)
        request.setValue("CodexSwitch/\(MacUpdatePolicy.current)", forHTTPHeaderField: "User-Agent")
        request.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        let (bytes, response) = try await session.bytes(for: request, delegate: self)
        guard let http = response as? HTTPURLResponse, http.statusCode == 200, http.url.map(MacUpdatePolicy.trusted) == true, response.expectedContentLength <= limit else { throw URLError(.badServerResponse) }
        var output: FileHandle?
        if let destination = destination {
            guard FileManager.default.createFile(atPath: destination.path, contents: nil, attributes: [.posixPermissions: 0o600]) else { throw CocoaError(.fileWriteNoPermission) }
            output = try FileHandle(forWritingTo: destination)
        }
        defer { try? output?.close() }
        var buffer = Data(), data = Data(), count: Int64 = 0
        for try await byte in bytes {
            try Task.checkCancellation()
            count += 1
            guard count <= limit else { throw CocoaError(.fileReadTooLarge) }
            buffer.append(byte)
            if buffer.count >= 65536 {
                if let output = output { try output.write(contentsOf: buffer) } else { data.append(buffer) }
                buffer.removeAll(keepingCapacity: true)
                progress?(Double(count) / Double(limit))
            }
        }
        if let output = output { try output.write(contentsOf: buffer); try output.synchronize() } else { data.append(buffer) }
        progress?(1)
        return data
    }
    func check() async throws -> MacUpdatePackage? { try MacUpdatePolicy.select(await read(MacUpdatePolicy.endpoint, limit: 2097152)) }
    func download(_ package: MacUpdatePackage, to url: URL, progress: @escaping (Double) -> Void) async throws {
        do {
            _ = try await read(package.url, limit: package.size, destination: url, progress: progress)
            try MacUpdatePolicy.verify(url, package: package)
        } catch { try? FileManager.default.removeItem(at: url); throw error }
    }
}
