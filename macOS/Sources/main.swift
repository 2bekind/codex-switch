// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import AppKit
import SwiftUI
import UserNotifications
import Carbon
import ServiceManagement

func applicationIcon() -> NSImage {
    if let url = Bundle.main.url(forResource: "AppIcon", withExtension: "png"), let image = NSImage(contentsOf: url) { return image }
    return NSImage(size: NSSize(width: 28, height: 28))
}

final class SwitchWindow: NSWindow {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }
}

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate, UNUserNotificationCenterDelegate {
    private var window: NSWindow!
    private var status: NSStatusItem!
    private var model: AppModel!
    func applicationDidFinishLaunching(_ notification: Notification) {
        if NSRunningApplication.runningApplications(withBundleIdentifier: Bundle.main.bundleIdentifier ?? "to.swixhub.codex-switch").contains(where: { $0.processIdentifier != ProcessInfo.processInfo.processIdentifier }) { NSApp.terminate(nil); return }
        model = AppModel()
        let root = MainView(model: model)
        let hosting = NSHostingView(rootView: root)
        window = SwitchWindow(contentRect: NSRect(x: 0, y: 0, width: 620, height: 730), styleMask: [.borderless, .closable, .miniaturizable], backing: .buffered, defer: false)
        window.title = "Codex Switch"
        window.titleVisibility = .hidden
        window.titlebarAppearsTransparent = true
        window.isMovableByWindowBackground = true
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = true
        window.contentView = hosting
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.collectionBehavior = [.fullScreenNone]
        window.standardWindowButton(.closeButton)?.isHidden = true
        window.standardWindowButton(.miniaturizeButton)?.isHidden = true
        window.standardWindowButton(.zoomButton)?.isHidden = true
        window.contentMinSize = NSSize(width: 620, height: 730)
        window.contentMaxSize = NSSize(width: 620, height: 730)
        window.center()
        let menu = NSMenu()
        let appItem = NSMenuItem()
        let appMenu = NSMenu()
        appMenu.addItem(withTitle: "Show Codex Switch", action: #selector(show), keyEquivalent: "0")
        appMenu.addItem(.separator())
        appMenu.addItem(withTitle: "Quit Codex Switch", action: #selector(quit), keyEquivalent: "q")
        appItem.submenu = appMenu
        menu.addItem(appItem)
        let editItem = NSMenuItem()
        let editMenu = NSMenu(title: "Edit")
        for (title, action, key) in [("Undo", "undo:", "z"), ("Cut", "cut:", "x"), ("Copy", "copy:", "c"), ("Paste", "paste:", "v"), ("Select All", "selectAll:", "a")] { editMenu.addItem(withTitle: title, action: Selector(action), keyEquivalent: key) }
        editItem.submenu = editMenu
        menu.addItem(editItem)
        NSApp.mainMenu = menu
        status = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let statusImage = applicationIcon()
        statusImage.size = NSSize(width: 19, height: 19)
        status.button?.image = statusImage
        status.button?.toolTip = "Codex Switch"
        status.button?.target = self
        status.button?.action = #selector(statusClick)
        status.button?.sendAction(on: [.leftMouseUp, .rightMouseUp])
        UNUserNotificationCenter.current().delegate = self
        #if DIAGNOSTICS
        if CommandLine.arguments.contains("--ui-smoke") {
            configureSmoke()
            show()
            if let index = CommandLine.arguments.firstIndex(of: "--update-host"), CommandLine.arguments.count > index + 1 {
                let folder = URL(fileURLWithPath: CommandLine.arguments[index + 1])
                Task {
                    do {
                        let package = try JSONDecoder().decode(MacUpdatePackage.self, from: Data(contentsOf: folder.appendingPathComponent("fixture.json")))
                        try await MacUpdateInstaller.prepare(folder, package: package)
                        NSApp.terminate(nil)
                    } catch {
                        try? String(describing: error).write(to: folder.appendingPathComponent("host-failure"), atomically: true, encoding: .utf8)
                        fputs("UPDATE_HOST_FAILED \(error)\n", stderr); exit(1)
                    }
                }
                return
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 3) { self.finishSmoke() }
            return
        }
        #endif
        model.begin()
        MacUpdateInstaller.acknowledge()
        let startup = NSAppleEventManager.shared().currentAppleEvent?.eventID == kAEOpenApplication && NSAppleEventManager.shared().currentAppleEvent?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
        if startup && model.preferences.hidden { NSApp.setActivationPolicy(.accessory) }
        else { show() }
    }
    @objc func show() { NSApp.setActivationPolicy(.regular); window.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true) }
    @objc func quit() { model.cancelLogin(); NSApp.terminate(nil) }
    @objc func statusClick() {
        if NSApp.currentEvent?.type == .rightMouseUp {
            let menu = NSMenu()
            menu.addItem(withTitle: model.preferences.language == "ru" ? "Открыть" : "Open", action: #selector(show), keyEquivalent: "").target = self
            menu.addItem(.separator())
            menu.addItem(withTitle: model.preferences.language == "ru" ? "Выйти" : "Quit", action: #selector(quit), keyEquivalent: "").target = self
            status.menu = menu
            status.button?.performClick(nil)
            status.menu = nil
        } else { show() }
    }
    func windowShouldClose(_ sender: NSWindow) -> Bool { sender.orderOut(nil); NSApp.setActivationPolicy(.accessory); return false }
    func windowShouldZoom(_ window: NSWindow, toFrame newFrame: NSRect) -> Bool { false }
    func windowDidUpdate(_ notification: Notification) {
        func strip(_ view: NSView) {
            if let scroll = view as? NSScrollView { scroll.hasVerticalScroller = false; scroll.hasHorizontalScroller = false; scroll.autohidesScrollers = true }
            for child in view.subviews { strip(child) }
        }
        if let view = window?.contentView { strip(view) }
    }
    func applicationDidBecomeActive(_ notification: Notification) {
        model?.startup = SMAppService.mainApp.status == .enabled
        if !CommandLine.arguments.contains("--ui-smoke") { Task { await model?.updates.check() } }
    }
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool { show(); return true }
    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification, withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void) { completionHandler([.banner, .sound]) }
    #if DIAGNOSTICS
    func configureSmoke() {
        model.preferences.language = CommandLine.arguments.contains("--ru") ? "ru" : "en"
        model.preferences.light = CommandLine.arguments.contains("--light")
        if CommandLine.arguments.contains("--update") { model.updates.offer = MacUpdatePackage(version: "1.9.2", url: URL(string: "https://github.com/2bekind/codex-switch/releases/download/v1.9.2/Codex.Switch.macOS.zip")!, digest: String(repeating: "0", count: 64), size: 1024) }
        model.accounts = [
            SavedAccount(id: String(repeating: "a", count: 64), name: "swix", email: "swix@example.com", note: "Main account", plan: "plus", expires: ISO8601DateFormatter().string(from: Date().addingTimeInterval(20 * 86400)), limits: [LimitWindow(feature: "", used: 37, seconds: 18000, reset: Date().addingTimeInterval(7200).timeIntervalSince1970), LimitWindow(feature: "", used: 58, seconds: 604800, reset: Date().addingTimeInterval(172800).timeIntervalSince1970)]),
            SavedAccount(id: String(repeating: "b", count: 64), name: "dot", email: "dot@example.com", plan: "free", limits: [LimitWindow(feature: "", used: 15, seconds: 18000, reset: Date().addingTimeInterval(3600).timeIntervalSince1970)])
        ]
        model.active = model.accounts.first?.id
        if CommandLine.arguments.contains("--reset-preview") {
            model.announcement = ResetAnnouncement(id: "2131494304573215049", at: Date().addingTimeInterval(3600), kind: "by")
        }
    }
    func finishSmoke() {
        guard let view = window.contentView else { exit(1) }
        let destination = ProcessInfo.processInfo.environment["SMOKE_OUTPUT"] ?? "/tmp/codex-switch-macos.png"
        if let capture = CGWindowListCreateImage(.null, .optionIncludingWindow, CGWindowID(window.windowNumber), [.boundsIgnoreFraming, .bestResolution]) {
            let bitmap = NSBitmapImageRep(cgImage: capture)
            if let data = bitmap.representation(using: .png, properties: [:]) { try? data.write(to: URL(fileURLWithPath: destination)) }
        } else if let bitmap = view.bitmapImageRepForCachingDisplay(in: view.bounds) {
            view.cacheDisplay(in: view.bounds, to: bitmap)
            if let data = bitmap.representation(using: .png, properties: [:]) { try? data.write(to: URL(fileURLWithPath: destination)) }
        }
        guard window.isVisible, abs(view.bounds.width - 620) < 1, abs(view.bounds.height - 730) < 1, model.accounts.count == 2, !window.styleMask.contains(.resizable) else { fputs("UI_SMOKE_FAILED visible=\(window.isVisible) size=\(view.bounds) accounts=\(model.accounts.count)\n", stderr); exit(1) }
        print("PASS: macOS window, fixed bounds, two accounts and native rendering")
        NSApp.terminate(nil)
    }
    #endif
}

@main struct Launcher {
    @MainActor static func main() {
        if MacUpdateInstaller.handle() { return }
        #if DIAGNOSTICS
        if CommandLine.arguments.count == 3, CommandLine.arguments[1] == "--update-complete", UUID(uuidString: CommandLine.arguments[2]) != nil, FileManager.default.fileExists(atPath: MacUpdateInstaller.root.appendingPathComponent(CommandLine.arguments[2]).appendingPathComponent("test-failure").path) { return }
        #endif
        let app = NSApplication.shared
        let delegate = AppDelegate()
        app.delegate = delegate
        app.setActivationPolicy(.regular)
        withExtendedLifetime(delegate) { app.run() }
    }
}
