// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import AppKit
import Foundation
import Darwin

enum MacUpdateInstaller {
    struct Request: Codable {
        let target: URL
        let parent: Int32
        let started: Date
        let package: MacUpdatePackage
    }
    static var root: URL { FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Codex Switch/updates") }
    static func stage() throws -> URL {
        let folder = root.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        return folder
    }
    static func valid(_ folder: URL) -> Bool {
        UUID(uuidString: folder.lastPathComponent) != nil && folder.deletingLastPathComponent().standardizedFileURL == root.standardizedFileURL && folder.resolvingSymlinksInPath().standardizedFileURL == folder.standardizedFileURL
    }
    static func command(_ executable: String, _ arguments: [String]) throws {
        let process = Process()
        let errors = Pipe()
        process.executableURL = URL(fileURLWithPath: executable); process.arguments = arguments
        process.standardOutput = FileHandle.nullDevice; process.standardError = errors
        try process.run()
        let message = errors.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else { throw NSError(domain: "CodexSwitch.Update", code: Int(process.terminationStatus), userInfo: [NSLocalizedDescriptionKey: executable + ": " + String(decoding: message.prefix(2048), as: UTF8.self)]) }
    }
    static func verifyBundle(_ app: URL, version: String) throws {
        let data = try Data(contentsOf: app.appendingPathComponent("Contents/Info.plist"))
        let info = try PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any]
        guard info?["CFBundleIdentifier"] as? String == "to.swixhub.codex-switch", info?["CFBundleShortVersionString"] as? String == version, info?["CFBundleExecutable"] as? String == "Codex Switch" else { throw NSError(domain: "CodexSwitch.Update", code: 1, userInfo: [NSLocalizedDescriptionKey: "Update bundle metadata mismatch"]) }
        let executable = app.appendingPathComponent("Contents/MacOS/Codex Switch")
        let bytes = try Data(contentsOf: executable, options: .mappedIfSafe)
        guard bytes.count >= 8, Array(bytes.prefix(4)) == [0xca, 0xfe, 0xba, 0xbe] else { throw CocoaError(.fileReadInapplicableStringEncoding) }
        try command("/usr/bin/lipo", [executable.path, "-verify_arch", "arm64", "x86_64"])
        try command("/usr/bin/codesign", ["--verify", "--deep", "--strict", app.path])
    }
    static func prepare(_ folder: URL, package: MacUpdatePackage) async throws {
        guard valid(folder), let executable = Bundle.main.executableURL, !Bundle.main.bundleURL.path.hasPrefix("/Volumes/"), FileManager.default.isWritableFile(atPath: Bundle.main.bundleURL.deletingLastPathComponent().path), let started = NSRunningApplication.current.launchDate else { throw CocoaError(.fileWriteNoPermission) }
        let archive = folder.appendingPathComponent("package.zip")
        try MacUpdatePolicy.verify(archive, package: package)
        try MacUpdatePolicy.validateArchive(Data(contentsOf: archive, options: .mappedIfSafe))
        let extracted = folder.appendingPathComponent("extracted")
        try command("/usr/bin/ditto", ["-x", "-k", archive.path, extracted.path])
        try verifyBundle(extracted.appendingPathComponent("Codex Switch.app"), version: package.version)
        let request = Request(target: Bundle.main.bundleURL, parent: ProcessInfo.processInfo.processIdentifier, started: started, package: package)
        try JSONEncoder().encode(request).write(to: folder.appendingPathComponent("request.json"), options: .atomic)
        let helper = folder.appendingPathComponent("installer")
        try FileManager.default.copyItem(at: executable, to: helper)
        try FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: helper.path)
        let process = Process(); process.executableURL = helper; process.arguments = ["--apply-update", folder.path]
        process.standardOutput = FileHandle.nullDevice; process.standardError = FileHandle.nullDevice
        try process.run()
        for _ in 0..<100 {
            if FileManager.default.fileExists(atPath: folder.appendingPathComponent("ready").path) { return }
            try await Task.sleep(nanoseconds: 100_000_000)
            if !process.isRunning { break }
        }
        _ = FileManager.default.createFile(atPath: folder.appendingPathComponent("cancel").path, contents: Data())
        throw CocoaError(.executableLoad)
    }
    static func handle() -> Bool {
        let args = CommandLine.arguments
        guard args.count == 3, args[1] == "--apply-update" else { return false }
        do { try apply(URL(fileURLWithPath: args[2])) } catch { }
        return true
    }
    static func apply(_ folder: URL) throws {
        guard valid(folder), Bundle.main.executableURL?.standardizedFileURL == folder.appendingPathComponent("installer").standardizedFileURL else { throw CocoaError(.fileReadNoPermission) }
        let file = folder.appendingPathComponent("request.json")
        let attributes = try FileManager.default.attributesOfItem(atPath: file.path)
        guard let modified = attributes[.modificationDate] as? Date, Date().timeIntervalSince(modified) < 600 else { return }
        let request = try JSONDecoder().decode(Request.self, from: Data(contentsOf: file))
        guard let parent = NSRunningApplication(processIdentifier: request.parent), parent.bundleURL?.standardizedFileURL == request.target.standardizedFileURL, parent.launchDate == request.started, Bundle(url: request.target)?.bundleIdentifier == "to.swixhub.codex-switch" else { return }
        let archive = folder.appendingPathComponent("package.zip")
        try MacUpdatePolicy.verify(archive, package: request.package)
        let app = folder.appendingPathComponent("extracted/Codex Switch.app")
        try verifyBundle(app, version: request.package.version)
        guard let installed = Bundle(url: request.target)?.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String, let old = AppVersion(installed), let next = AppVersion(request.package.version), next > old else { return }
        _ = FileManager.default.createFile(atPath: folder.appendingPathComponent("ready").path, contents: Data())
        for _ in 0..<600 {
            if parent.isTerminated || kill(request.parent, 0) != 0 { break }
            Thread.sleep(forTimeInterval: 0.1)
        }
        guard parent.isTerminated || kill(request.parent, 0) != 0, !FileManager.default.fileExists(atPath: folder.appendingPathComponent("cancel").path) else { return }
        let staged = request.target.deletingLastPathComponent().appendingPathComponent(".Codex Switch.\(folder.lastPathComponent).app")
        let backupName = ".Codex Switch.\(folder.lastPathComponent).previous.app"
        let backup = request.target.deletingLastPathComponent().appendingPathComponent(backupName)
        var replaced = false
        let launched = Date()
        do {
            try FileManager.default.copyItem(at: app, to: staged)
            try verifyBundle(staged, version: request.package.version)
            _ = try FileManager.default.replaceItemAt(request.target, withItemAt: staged, backupItemName: backupName, options: [.usingNewMetadataOnly, .withoutDeletingBackupItem])
            replaced = true
            _ = FileManager.default.createFile(atPath: folder.appendingPathComponent("installed").path, contents: Data())
            try command("/usr/bin/open", ["-n", request.target.path, "--args", "--update-complete", folder.lastPathComponent])
            for _ in 0..<450 {
                if FileManager.default.fileExists(atPath: folder.appendingPathComponent("complete").path) { try? FileManager.default.removeItem(at: backup); return }
                Thread.sleep(forTimeInterval: 0.1)
            }
            throw CocoaError(.executableLoad)
        } catch {
            if replaced {
                for instance in NSRunningApplication.runningApplications(withBundleIdentifier: "to.swixhub.codex-switch") where instance.bundleURL?.standardizedFileURL == request.target.standardizedFileURL && (instance.launchDate ?? .distantPast) >= launched { instance.forceTerminate() }
                Thread.sleep(forTimeInterval: 0.5)
                _ = try FileManager.default.replaceItemAt(request.target, withItemAt: backup)
                _ = FileManager.default.createFile(atPath: folder.appendingPathComponent("rolled-back").path, contents: Data())
            }
            try? command("/usr/bin/open", ["-n", request.target.path])
            throw error
        }
    }
    static func acknowledge() {
        let args = CommandLine.arguments
        guard args.count == 3, args[1] == "--update-complete", UUID(uuidString: args[2]) != nil else { return }
        let folder = root.appendingPathComponent(args[2])
        guard valid(folder), let data = try? Data(contentsOf: folder.appendingPathComponent("request.json")), let request = try? JSONDecoder().decode(Request.self, from: data), request.target.standardizedFileURL == Bundle.main.bundleURL.standardizedFileURL, request.package.version == MacUpdatePolicy.current else { return }
        _ = FileManager.default.createFile(atPath: folder.appendingPathComponent("complete").path, contents: Data())
    }
}

@MainActor final class MacAppUpdates: ObservableObject {
    @Published var offer: MacUpdatePackage?
    @Published var downloading = false
    @Published var installing = false
    @Published var progress: Double = 0
    @Published var failed = false
    private var pending: MacUpdatePackage?
    private var checked = Date.distantPast
    private var deferred = Date.distantPast
    private var checking = false
    private var timer: Timer?
    private var download: Task<Void, Never>?
    private let client = MacUpdateClient()
    func start() {
        Task { await check() }
        timer = Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { [weak self] _ in
            guard let owner = self else { return }
            Task { @MainActor in await owner.check() }
        }
    }
    func check() async {
        guard !checking else { return }
        if Date().timeIntervalSince(checked) >= 900 {
            checking = true; checked = Date()
            if let update = try? await client.check() {
                if pending?.version != update.version { deferred = .distantPast }
                pending = update
            }
            checking = false
        }
        if Date() >= deferred, !downloading { offer = pending }
    }
    func later() {
        guard !installing else { return }
        deferred = Date().addingTimeInterval(21600); offer = nil; download?.cancel()
    }
    func install() {
        guard let package = offer, !downloading else { return }
        downloading = true; failed = false; progress = 0
        download = Task {
            defer { downloading = false; installing = false; download = nil }
            do {
                let folder = try MacUpdateInstaller.stage()
                try await client.download(package, to: folder.appendingPathComponent("package.zip")) { value in Task { @MainActor in self.progress = value } }
                try Task.checkCancellation()
                installing = true
                try await MacUpdateInstaller.prepare(folder, package: package)
                NSApp.terminate(nil)
            } catch is CancellationError { }
            catch { if !Task.isCancelled { failed = true } }
        }
    }
}
