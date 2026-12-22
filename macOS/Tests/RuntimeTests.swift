// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import AppKit
import Foundation

@main struct RuntimeTests {
    @MainActor static func main() {
        let application = NSApplication.shared
        application.setActivationPolicy(.accessory)
        Task { @MainActor in
            do {
                let runtime = MacRuntime()
                guard let app = runtime.application, let cli = runtime.cli, Bundle(url: app)?.bundleIdentifier == "com.openai.codex" else { throw SwitchError.message("Installed Codex was not found") }
                print("PASS: installed Codex application and bundled CLI discovery")
                let version = Process()
                version.executableURL = cli
                version.arguments = ["--version"]
                version.standardOutput = FileHandle.nullDevice
                version.standardError = FileHandle.nullDevice
                try version.run()
                version.waitUntilExit()
                guard version.terminationStatus == 0 else { throw SwitchError.message("Bundled CLI failed") }
                print("PASS: bundled Codex CLI launches on macOS")
                try await runtime.start()
                guard runtime.running() else { throw SwitchError.message("Codex did not launch") }
                print("PASS: real Codex desktop starts")
                let backend = Process()
                backend.executableURL = cli
                backend.arguments = ["app-server"]
                backend.standardInput = Pipe()
                backend.standardOutput = FileHandle.nullDevice
                backend.standardError = FileHandle.nullDevice
                try backend.run()
                try await Task.sleep(nanoseconds: 1_000_000_000)
                guard backend.isRunning else { throw SwitchError.message("Backend fixture did not remain running") }
                try await runtime.stop()
                guard !runtime.running(), !backend.isRunning else { throw SwitchError.message("Codex processes survived shutdown") }
                print("PASS: real Codex desktop and bundled backend stop completely")
                try await runtime.start()
                guard runtime.running() else { throw SwitchError.message("Codex did not restart") }
                try await runtime.stop()
                print("PASS: real Codex desktop restarts independently")
                NSApp.terminate(nil)
            } catch {
                fputs("RUNTIME_FAILED: \(error.localizedDescription)\n", stderr)
                exit(1)
            }
        }
        application.run()
    }
}
