import AppKit
import WebKit
import UniformTypeIdentifiers
import Darwin
import IOKit.pwr_mgt
import IOKit

final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate, WKScriptMessageHandler, WKNavigationDelegate {
    var window: NSWindow!
    var web: WKWebView!
    var status: NSStatusItem!
    var widget: NSPanel?
    var widgetItems: [[String: Any]] = []
    var store: NativeStore!
    var server: LocalServer!
    var instanceFD: Int32 = -1
    var powerPort: IONotificationPortRef?
    var powerConnection: io_connect_t = 0
    var powerNotifier: io_object_t = 0
    var quitPending = false
    var selfTest = false
    let origin = "http://127.0.0.1:47983"
    func applicationDidFinishLaunching(_ notification: Notification) {
        do {
            let args = CommandLine.arguments
            let root: URL
            if let index = args.firstIndex(of: "--self-test-root"), args.count > index + 1 {
                root = URL(fileURLWithPath: args[index + 1]); selfTest = true
                guard !FileManager.default.fileExists(atPath: root.path) else { throw StoreError.occupied }
            } else {
                root = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("org.shixu.mac")
            }
            store = try NativeStore(root: root)
            instanceFD = open(root.appendingPathComponent(".instance").path, O_CREAT | O_RDWR, 0o600)
            guard instanceFD >= 0, flock(instanceFD, LOCK_EX | LOCK_NB) == 0 else {
                for app in NSRunningApplication.runningApplications(withBundleIdentifier: "org.shixu.mac") where app.processIdentifier != ProcessInfo.processInfo.processIdentifier { app.activate(options: [.activateAllWindows]) }
                exit(0)
            }
            makeMenus()
            let configuration = WKWebViewConfiguration()
            configuration.websiteDataStore = selfTest ? .nonPersistent() : .default()
            configuration.userContentController.add(self, name: "native")
            web = WKWebView(frame: .zero, configuration: configuration); web.navigationDelegate = self
            window = NSWindow(contentRect: NSRect(x: 0,y: 0,width: 1180,height: 800), styleMask: [.titled,.closable,.miniaturizable,.resizable], backing: .buffered, defer: false)
            window.title = "拾序"; window.minSize = NSSize(width: 760,height: 560); window.contentView = web; window.delegate = self; window.center()
            server = LocalServer(root: Bundle.main.resourceURL!.appendingPathComponent("Web"))
            try server.start { [weak self] error in
                guard let self = self else { return }
                if let error = error { self.fail(error); return }
                self.web.load(URLRequest(url: URL(string: self.origin + "/")!)); self.showMain()
                do { if try self.store.settings()["WidgetVisible"] as? Bool == true { try self.showWidget(true) } } catch { self.fail(error) }
            }
            try registerPowerNotifications()
        } catch { fail(error) }
    }
    func fail(_ error: Error) {
        if selfTest { fputs("Native self-test failed: \(error)\n", stderr); exit(1) }
        let alert = NSAlert(); alert.messageText = "拾序无法完成操作"; alert.informativeText = String(describing: error); alert.runModal()
    }
    func makeMenus() {
        let main = NSMenu(); let appItem = NSMenuItem(); main.addItem(appItem)
        let menu = NSMenu(); menu.addItem(withTitle: "显示拾序", action: #selector(showMain), keyEquivalent: "1").target = self
        menu.addItem(withTitle: "隐藏拾序", action: #selector(hideMain), keyEquivalent: "h").target = self
        menu.addItem(.separator()); menu.addItem(withTitle: "退出拾序", action: #selector(quit), keyEquivalent: "q").target = self
        appItem.submenu = menu
        let edit = NSMenuItem(); edit.title = "编辑"; let editMenu = NSMenu(title: "编辑")
        for (title,action,key) in [("撤销","undo:","z"),("剪切","cut:","x"),("复制","copy:","c"),("粘贴","paste:","v"),("全选","selectAll:","a")] { editMenu.addItem(withTitle: title, action: Selector(action), keyEquivalent: key) }
        edit.submenu = editMenu; main.addItem(edit); NSApp.mainMenu = main
        status = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength); status.button?.title = "拾序"; status.menu = menu.copy() as? NSMenu
    }
    @objc func showMain() { window?.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true) }
    @objc func hideMain() { window?.orderOut(nil) }
    @objc func quit() { NSApp.terminate(nil) }
    func windowShouldClose(_ sender: NSWindow) -> Bool {
        if sender === widget {
            do { try showWidget(false) } catch { fail(error) }
            return false
        }
        sender.orderOut(nil); return false
    }
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool { showMain(); return true }
    func pause(reportErrors: Bool = true, _ completion: @escaping (Bool) -> Void) {
        guard web != nil else { completion(true); return }
        web.callAsyncJavaScript("if(typeof window.nativeEvent !== 'function') throw new Error('页面尚未就绪'); await window.nativeEvent('pause'); return true", arguments: [:], in: nil, in: .page) { result in
            switch result { case .success: completion(true); case .failure(let error): if reportErrors { self.fail(error) } else { fputs("Failed to pause before sleep: \(error)\n", stderr) }; completion(false) }
        }
    }
    func registerPowerNotifications() throws {
        powerConnection = IORegisterForSystemPower(Unmanaged.passUnretained(self).toOpaque(), &powerPort, { context, _, message, argument in
            guard let context = context else { return }
            let delegate = Unmanaged<AppDelegate>.fromOpaque(context).takeUnretainedValue()
            let token = Int(bitPattern: argument)
            if message == shixuCanSystemSleep() {
                IOAllowPowerChange(delegate.powerConnection, token)
            } else if message == shixuSystemWillSleep() {
                // The power manager waits for this acknowledgement (up to its OS deadline).
                delegate.pause(reportErrors: false) { _ in IOAllowPowerChange(delegate.powerConnection, token) }
            }
        }, &powerNotifier)
        guard powerConnection != 0, let port = powerPort, let source = IONotificationPortGetRunLoopSource(port) else { throw StoreError.invalid }
        CFRunLoopAddSource(CFRunLoopGetMain(), source.takeUnretainedValue(), .commonModes)
    }
    func applicationWillTerminate(_ notification: Notification) {
        if powerNotifier != 0 { IODeregisterForSystemPower(&powerNotifier) }
        if powerConnection != 0 { IOServiceClose(powerConnection) }
        if let port = powerPort { IONotificationPortDestroy(port) }
    }
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        if quitPending { return .terminateCancel }; quitPending = true
        pause { ok in self.quitPending = false; NSApp.reply(toApplicationShouldTerminate: ok) }; return .terminateLater
    }
    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction, decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        guard let url = action.request.url, url.scheme == "http", url.host == "127.0.0.1", url.port == 47983 else { decisionHandler(.cancel); return }; decisionHandler(.allow)
    }
    func reply(_ id: Any, _ result: Any?, _ error: String? = nil) {
        guard JSONSerialization.isValidJSONObject([id,result ?? NSNull(),error.map { $0 as Any } ?? NSNull()]), let bytes = try? JSONSerialization.data(withJSONObject: [id,result ?? NSNull(),error.map { $0 as Any } ?? NSNull()]), let json = String(data: bytes,encoding: .utf8) else { return }
        web.evaluateJavaScript("window.__shixuReply(...\(json))", completionHandler: nil)
    }
    func userContentController(_ controller: WKUserContentController, didReceive message: WKScriptMessage) {
        let security = message.frameInfo.securityOrigin
        guard message.frameInfo.isMainFrame, security.protocol == "http", security.host == "127.0.0.1", security.port == 47983,
              let body = message.body as? [String: Any], let id = body["id"], let method = body["method"] as? String else { return }
        let args = body["args"] as? [String: Any] ?? [:]
        do {
            var result: Any? = nil
            switch method {
            case "loadLogin": result = try LoginVault(enabled: !selfTest).load()
            case "saveLogin":
                guard let value = args["value"] as? [String: Any] else { throw LoginVaultError.invalidSession }
                try LoginVault(enabled: !selfTest).save(value); result = true
            case "clearLogin": try LoginVault(enabled: !selfTest).clear(); result = true
            case "loadRecord": guard let key = args["key"] as? String else { throw StoreError.invalid }; result = try store.load(key)
            case "saveRecord": guard let key = args["key"] as? String, let record = args["record"] as? [String: Any], let expected = args["expectedRevision"] as? Int else { throw StoreError.invalid }; result = try store.save(key, record: record, expected: expected)
            case "getSettings": result = try store.settings()
            case "saveSettings": guard let settings = args["settings"] as? [String: Any] else { throw StoreError.invalid }; result = try store.saveSettings(settings)
            case "exportFile": guard let text = args["text"] as? String else { throw StoreError.invalid }; let panel = NSSavePanel(); panel.nameFieldStringValue = URL(fileURLWithPath: args["name"] as? String ?? "拾序备份.json").lastPathComponent; if panel.runModal() == .OK, let url = panel.url { try Data(text.utf8).write(to: url, options: .atomic); result = true } else { result = false }
            case "importFile": let panel = NSOpenPanel(); panel.allowedContentTypes = [.json]; if panel.runModal() == .OK, let url = panel.url { result = try String(contentsOf: url,encoding: .utf8) }
            case "chooseBackground": let panel = NSOpenPanel(); panel.allowedContentTypes = [.png,.jpeg]; if panel.runModal() == .OK, let url = panel.url { let bytes = try Data(contentsOf: url); guard bytes.count <= 20_000_000 else { throw StoreError.invalid }; result = "data:image/\(url.pathExtension.lowercased() == "png" ? "png" : "jpeg");base64," + bytes.base64EncodedString() }
            case "chooseDataDirectory": let panel = NSOpenPanel(); panel.canChooseFiles = false; panel.canChooseDirectories = true; panel.canCreateDirectories = true; if panel.runModal() == .OK, let url = panel.url { result = try store.migrate(to: url) } else { result = try store.settings() }
            case "openDataDirectory": NSWorkspace.shared.open(store.data); result = true
            case "showWidget": try showWidget(args["visible"] as? Bool ?? true); result = true
            case "resetWidgetPosition":
                if widget == nil { try showWidget(false) }
                widget?.setFrame(NSRect(x: 80, y: 100, width: 310, height: 400), display: true)
                if !selfTest { widget?.saveFrame(usingName: "ShixuDesktopWidget") }
                result = true
            case "setWidgetData": updateWidget(args["items"] as? [[String: Any]] ?? []); result = true
            case "notify": notify(title: args["title"] as? String ?? "拾序", body: args["body"] as? String ?? ""); result = true
            default: throw StoreError.invalid
            }
            reply(id,result)
        } catch { reply(id,nil,String(describing: error)) }
    }
    func showWidget(_ visible: Bool) throws {
        var settings = try store.settings(); settings["WidgetVisible"] = visible
        _ = try store.saveSettings(settings)
        if widget == nil {
            let panel = NSPanel(contentRect: NSRect(x: 80,y: 100,width: 310,height: 400), styleMask: [.titled,.closable,.resizable,.utilityWindow,.nonactivatingPanel], backing: .buffered, defer: false)
            panel.title = "拾序待办"; panel.isFloatingPanel = false; panel.level = .normal; panel.isMovableByWindowBackground = true; panel.collectionBehavior = [.canJoinAllSpaces]; panel.hidesOnDeactivate = false; panel.minSize = NSSize(width: 230,height: 160)
            panel.delegate = self
            if !selfTest {
                _ = panel.setFrameAutosaveName("ShixuDesktopWidget")
                _ = panel.setFrameUsingName("ShixuDesktopWidget")
            }
            widget = panel; updateWidget(widgetItems)
        }
        if visible { widget?.orderFrontRegardless() } else { widget?.orderOut(nil) }
    }
    func updateWidget(_ items: [[String: Any]]) {
        widgetItems = items
        guard let panel = widget else { return }
        let effect = NSVisualEffectView(); effect.material = .hudWindow; effect.blendingMode = .behindWindow; effect.state = .active
        let scroll = NSScrollView(); scroll.translatesAutoresizingMaskIntoConstraints = false; scroll.drawsBackground = false; scroll.hasVerticalScroller = true; effect.addSubview(scroll)
        NSLayoutConstraint.activate([scroll.leadingAnchor.constraint(equalTo: effect.leadingAnchor,constant: 12),scroll.trailingAnchor.constraint(equalTo: effect.trailingAnchor,constant: -12),scroll.topAnchor.constraint(equalTo: effect.topAnchor,constant: 12),scroll.bottomAnchor.constraint(equalTo: effect.bottomAnchor,constant: -12)])
        let stack = NSStackView(); stack.orientation = .vertical; stack.alignment = .leading; stack.spacing = 10
        for item in items.prefix(200) {
            guard let id = item["id"] as? String else { continue }
            let button = NSButton(checkboxWithTitle: item["title"] as? String ?? "待办", target: self, action: #selector(toggleWidget(_:)))
            button.identifier = NSUserInterfaceItemIdentifier(id); button.state = item["done"] as? Bool == true ? .on : .off; stack.addArrangedSubview(button)
        }
        stack.frame = NSRect(x: 0,y: 0,width: max(200,panel.frame.width - 40),height: CGFloat(max(1,items.count)) * 32); scroll.documentView = stack; panel.contentView = effect
    }
    @objc func toggleWidget(_ sender: NSButton) {
        guard let id = sender.identifier?.rawValue else { return }; sender.isEnabled = false
        web.callAsyncJavaScript("return await window.widgetToggle(id, done)", arguments: ["id":id,"done":sender.state == .on], in: nil, in: .page) { result in sender.isEnabled = true; if case .failure(let error) = result { sender.state = sender.state == .on ? .off : .on; self.fail(error) } }
    }
    func notify(title: String, body: String) {
        let panel = NSPanel(contentRect: NSRect(x: 0,y: 0,width: 340,height: 110),styleMask: [.titled,.nonactivatingPanel],backing: .buffered,defer: false)
        panel.title = title; panel.level = .floating; panel.isReleasedWhenClosed = false
        let text = NSTextField(wrappingLabelWithString: body); text.frame = NSRect(x: 16,y: 16,width: 308,height: 76); panel.contentView?.addSubview(text)
        if let screen = NSScreen.main { panel.setFrameOrigin(NSPoint(x: screen.visibleFrame.maxX - 360,y: screen.visibleFrame.maxY - 140)) }
        panel.orderFrontRegardless(); DispatchQueue.main.asyncAfter(deadline: .now() + 8) { panel.close() }
    }
    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        guard selfTest else { return }
        web.callAsyncJavaScript("await new Promise(r=>setTimeout(r,1000)); if (!document.querySelector('#content')) throw new Error('missing application content'); if (!crypto.subtle || !indexedDB || !navigator.locks) throw new Error('missing browser API'); if (typeof window.macSelfTest !== 'function') throw new Error('missing app self-test'); await window.macSelfTest(); return true", arguments: [:], in: nil, in: .page) { result in
            switch result { case .success: print("WKWebView offline secure-origin self-test passed"); exit(0); case .failure(let error): self.fail(error) }
        }
    }
}
@main struct ShixuMain {
    static func main() { let app = NSApplication.shared; let delegate = AppDelegate(); app.delegate = delegate; app.setActivationPolicy(.regular); app.run() }
}
