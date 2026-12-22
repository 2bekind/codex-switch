// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import Foundation
import CryptoKit

@main struct UpdateTests {
    static var total = 0
    static func check(_ value: @autoclosure () throws -> Bool, _ name: String) throws {
        guard try value() else { throw NSError(domain: name, code: 1) }
        total += 1; print("PASS: \(name)")
    }
    static func metadata(_ tag: String = "v1.9.2", name: String = "Codex.Switch.macOS.zip", digest: String = String(repeating: "0", count: 64), draft: Bool = false, prerelease: Bool = false, host: String = "github.com") throws -> Data {
        try JSONSerialization.data(withJSONObject: ["tag_name": tag, "draft": draft, "prerelease": prerelease, "assets": [["name": name, "state": "uploaded", "size": 1024, "digest": "sha256:" + digest, "browser_download_url": "https://\(host)/2bekind/codex-switch/releases/download/\(tag)/\(name)"]]])
    }
    static func archive(_ path: String, mode: UInt32 = 0x81a40000) -> Data {
        var entry = Data(repeating: 0, count: 46)
        func put(_ number: UInt32, at index: Int, width: Int) { for i in 0..<width { entry[index+i] = UInt8((number >> (i*8)) & 255) } }
        put(0x02014b50, at: 0, width: 4); put(UInt32(path.utf8.count), at: 28, width: 2); put(mode, at: 38, width: 4)
        entry.append(Data(path.utf8))
        let size = entry.count
        entry.append(Data(repeating: 0, count: 22))
        put(0x06054b50, at: size, width: 4); put(1, at: size + 10, width: 2); put(UInt32(size), at: size + 12, width: 4)
        return entry
    }
    static func rejects(_ body: () throws -> Void) -> Bool { do { try body(); return false } catch { return true } }
    static func main() async throws {
        try check(MacUpdatePolicy.select(metadata("v1.11.1"), current: "1.11.0")?.version == "1.11.1", "patch upgrade")
        try check(MacUpdatePolicy.select(metadata("v1.11.0"), current: "1.10.0")?.version == "1.11.0", "upgrade from 1.10.0 to 1.11.0")
        try check(AppVersion("1.10.0")! > AppVersion("1.9.9")!, "numeric version ordering")
        try check(MacUpdatePolicy.select(metadata("v1.10.0"), current: "1.9.3")?.version == "1.10.0", "upgrade from 1.9.3 to 1.10.0")
        try check(AppVersion("v1.9.2") == AppVersion("1.9.2.0"), "version normalization")
        try check(AppVersion("1.9.2-beta") == nil && AppVersion("1.9") == nil, "nonstable and malformed versions ignored")
        try check(MacUpdatePolicy.select(metadata(), current: "1.9.1")?.url.lastPathComponent == "Codex.Switch.macOS.zip", "universal Mac archive selected")
        try check(MacUpdatePolicy.select(metadata(), current: "1.9.2") == nil, "same version ignored")
        try check(MacUpdatePolicy.select(metadata(), current: "2.0.0") == nil, "downgrade ignored")
        try check(MacUpdatePolicy.select(metadata(draft: true), current: "1.9.1") == nil, "draft ignored")
        try check(MacUpdatePolicy.select(metadata(prerelease: true), current: "1.9.1") == nil, "prerelease ignored")
        try check(MacUpdatePolicy.select(metadata(name: "Codex.Switch.exe"), current: "1.9.1") == nil, "Windows asset rejected on Mac")
        try check(MacUpdatePolicy.select(metadata(digest: "bad"), current: "1.9.1") == nil, "invalid checksum metadata rejected")
        try check(MacUpdatePolicy.select(metadata(host: "example.com"), current: "1.9.1") == nil, "foreign download URL rejected")
        try check(!MacUpdatePolicy.trusted(URL(string: "http://github.com/file")!) && !MacUpdatePolicy.trusted(URL(string: "https://github.com.evil.test/file")!), "insecure redirects rejected")
        try MacUpdatePolicy.validateArchive(archive("Codex Switch.app/Contents/Info.plist")); try check(true, "bundle archive paths accepted")
        try check(rejects { try MacUpdatePolicy.validateArchive(archive("../../outside")) }, "zip traversal rejected")
        try check(rejects { try MacUpdatePolicy.validateArchive(archive("/tmp/outside")) }, "absolute zip paths rejected")
        try check(rejects { try MacUpdatePolicy.validateArchive(archive("Codex Switch.app/link", mode: 0xa1ff0000)) }, "zip symlinks rejected")
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let file = folder.appendingPathComponent("fixture.zip")
        let data = Data(repeating: 42, count: 1024); try data.write(to: file)
        let digest = SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
        let package = MacUpdatePackage(version: "1.9.2", url: URL(string: "https://github.com")!, digest: digest, size: 1024)
        try MacUpdatePolicy.verify(file, package: package); try check(true, "archive checksum accepted")
        try Data(repeating: 43, count: 1024).write(to: file)
        try check(rejects { try MacUpdatePolicy.verify(file, package: package) }, "tampered archive rejected")
        print("UPDATE TOTAL \(total)")
    }
}
