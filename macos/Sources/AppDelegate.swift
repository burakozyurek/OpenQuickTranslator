import Cocoa

final class AppDelegate: NSObject, NSApplicationDelegate {
    private let translator = TranslationService()
    private let llmService = LlmService()
    private let keyboardMonitor = KeyboardMonitor()
    private lazy var overlay = OverlayWindowController()

    private static let launchAgentLabel = "com.burakozyurek.openquicktranslator"

    private var llmSettings = LlmSettings.load()
    private var settingsWindowController: SettingsWindowController?
    private var startupBannerPanel: NSPanel?
    private var statusItem: NSStatusItem?
    private var accessibilityMenuItem: NSMenuItem?
    private var startAtLoginMenuItem: NSMenuItem?
    private var startupNotifyMenuItem: NSMenuItem?
    private var accessibilityGranted = false
    private var activeTranslationToken = UUID()
    private var activeExplainToken = UUID()

    func applicationDidFinishLaunching(_ notification: Notification) {
        overlay.onExplainRequested = { [weak self] translation in
            self?.handleExplainRequested(translation)
        }
        overlay.onSettingsRequested = { [weak self] in
            self?.openSettingsWindow(onSaved: nil)
        }

        let trusted = KeyboardMonitor.ensureAccessibilityPermission(prompt: true)
        keyboardMonitor.onDoubleCopyPressed = { [weak self] in
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.11) {
                self?.triggerTranslation()
            }
        }

        if trusted && keyboardMonitor.start() {
            accessibilityGranted = true
        } else {
            accessibilityGranted = false
            Timer.scheduledTimer(withTimeInterval: 2.0, repeats: true) { [weak self] timer in
                guard let self = self else {
                    timer.invalidate()
                    return
                }
                if KeyboardMonitor.ensureAccessibilityPermission(prompt: false) && self.keyboardMonitor.start() {
                    self.accessibilityGranted = true
                    self.syncMenuBarVisibility()
                    timer.invalidate()
                }
            }
        }

        syncMenuBarVisibility()

        if llmSettings.showStartupNotification && !llmSettings.hideMenuBarIcon {
            showStartupBanner()
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        // Re-launching QuickTranslateTR.app from Finder/Spotlight opens Settings (handy when menu bar icon is hidden)
        openSettingsWindow(onSaved: nil)
        return true
    }

    private func showStartupBanner() {
        let panel = NSPanel(
            contentRect: NSRect(x: 0, y: 0, width: 320, height: 58),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        panel.isFloatingPanel = true
        panel.level = .statusBar
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.ignoresMouseEvents = true

        let card = NSView(frame: NSRect(x: 0, y: 0, width: 320, height: 58))
        card.wantsLayer = true
        card.layer?.backgroundColor = NSColor(srgbRed: 0.118, green: 0.118, blue: 0.180, alpha: 0.95).cgColor
        card.layer?.cornerRadius = 10
        card.layer?.borderWidth = 1
        card.layer?.borderColor = NSColor(srgbRed: 0.537, green: 0.706, blue: 0.980, alpha: 0.6).cgColor

        let title = NSTextField(labelWithString: "QuickTranslate TR is running")
        title.font = .boldSystemFont(ofSize: 12.5)
        title.textColor = .white
        title.frame = NSRect(x: 14, y: 30, width: 292, height: 18)
        card.addSubview(title)

        let sub = NSTextField(labelWithString: "Hold ⌘ and press C twice to translate to Turkish.")
        sub.font = .systemFont(ofSize: 11)
        sub.textColor = NSColor(srgbRed: 0.651, green: 0.678, blue: 0.784, alpha: 1.0)
        sub.frame = NSRect(x: 14, y: 10, width: 292, height: 16)
        card.addSubview(sub)

        panel.contentView = card

        if let screen = NSScreen.main {
            let vf = screen.visibleFrame
            panel.setFrameOrigin(NSPoint(x: vf.maxX - 336, y: vf.maxY - 72))
        }

        panel.alphaValue = 0
        panel.orderFrontRegardless()
        self.startupBannerPanel = panel

        NSAnimationContext.runAnimationGroup { ctx in
            ctx.duration = 0.2
            panel.animator().alphaValue = 1.0
        }

        DispatchQueue.main.asyncAfter(deadline: .now() + 2.6) { [weak self] in
            guard let banner = self?.startupBannerPanel else { return }
            NSAnimationContext.runAnimationGroup({ ctx in
                ctx.duration = 0.35
                banner.animator().alphaValue = 0.0
            }, completionHandler: {
                banner.orderOut(nil)
                self?.startupBannerPanel = nil
            })
        }
    }

    private func syncMenuBarVisibility() {
        let shouldShow = !llmSettings.hideMenuBarIcon || !accessibilityGranted
        if shouldShow {
            if statusItem == nil {
                setupMenuBar()
            }
            updateAccessibilityUI(granted: accessibilityGranted)
            startAtLoginMenuItem?.state = isAutoStartEnabled() ? .on : .off
            startupNotifyMenuItem?.state = llmSettings.showStartupNotification ? .on : .off
        } else {
            if let item = statusItem {
                NSStatusBar.system.removeStatusItem(item)
                statusItem = nil
                accessibilityMenuItem = nil
                startAtLoginMenuItem = nil
                startupNotifyMenuItem = nil
            }
        }
    }

    private func setupMenuBar() {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        item.button?.title = "TR"
        item.button?.toolTip = "QuickTranslate TR — Hold ⌘ and press C twice"

        let menu = NSMenu()

        let header = NSMenuItem(title: "QuickTranslate TR (Hold ⌘ + press C twice)", action: nil, keyEquivalent: "")
        header.isEnabled = false
        menu.addItem(header)

        let accessStatus = NSMenuItem(title: "Accessibility: Checking...", action: #selector(openAccessibilitySettings), keyEquivalent: "")
        accessStatus.target = self
        menu.addItem(accessStatus)
        self.accessibilityMenuItem = accessStatus

        menu.addItem(.separator())

        let translateItem = NSMenuItem(title: "Translate Clipboard Now", action: #selector(translateClipboardMenuClicked), keyEquivalent: "t")
        translateItem.target = self
        menu.addItem(translateItem)

        let settingsItem = NSMenuItem(title: "Settings...", action: #selector(openSettingsMenuClicked), keyEquivalent: ",")
        settingsItem.target = self
        menu.addItem(settingsItem)

        let loginItem = NSMenuItem(title: "Start at Login", action: #selector(toggleStartAtLoginMenuClicked), keyEquivalent: "")
        loginItem.target = self
        loginItem.state = isAutoStartEnabled() ? .on : .off
        menu.addItem(loginItem)
        self.startAtLoginMenuItem = loginItem

        let notifyItem = NSMenuItem(title: "Show Startup Notification", action: #selector(toggleStartupNotificationMenuClicked), keyEquivalent: "")
        notifyItem.target = self
        notifyItem.state = llmSettings.showStartupNotification ? .on : .off
        menu.addItem(notifyItem)
        self.startupNotifyMenuItem = notifyItem

        let hideIconItem = NSMenuItem(title: "Hide Menu Bar Icon", action: #selector(hideMenuBarIconClicked), keyEquivalent: "")
        hideIconItem.target = self
        menu.addItem(hideIconItem)

        menu.addItem(.separator())

        let quitItem = NSMenuItem(title: "Quit", action: #selector(quitClicked), keyEquivalent: "q")
        quitItem.target = self
        menu.addItem(quitItem)

        item.menu = menu
        self.statusItem = item
    }

    private func updateAccessibilityUI(granted: Bool) {
        if granted {
            statusItem?.button?.title = "TR"
            statusItem?.button?.toolTip = "QuickTranslate TR — Hold ⌘ and press C twice"
            accessibilityMenuItem?.title = "Accessibility: Active ✓"
        } else {
            statusItem?.button?.title = "TR!"
            statusItem?.button?.toolTip = "QuickTranslate TR — Accessibility permission needed (click to open Settings)"
            accessibilityMenuItem?.title = "Accessibility: Permission Needed (Click to Fix)"
        }
    }

    @objc private func translateClipboardMenuClicked() {
        triggerTranslation()
    }

    @objc private func openSettingsMenuClicked() {
        openSettingsWindow(onSaved: nil)
    }

    @objc private func openAccessibilitySettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") {
            NSWorkspace.shared.open(url)
        }
    }

    @objc private func toggleStartAtLoginMenuClicked() {
        let next = !isAutoStartEnabled()
        setAutoStart(next)
        startAtLoginMenuItem?.state = isAutoStartEnabled() ? .on : .off
    }

    @objc private func toggleStartupNotificationMenuClicked() {
        llmSettings.showStartupNotification.toggle()
        llmSettings.save()
        startupNotifyMenuItem?.state = llmSettings.showStartupNotification ? .on : .off
    }

    @objc private func hideMenuBarIconClicked() {
        llmSettings.hideMenuBarIcon = true
        llmSettings.save()
        syncMenuBarVisibility()
    }

    @objc private func quitClicked() {
        NSApp.terminate(nil)
    }

    private func launchAgentURL() -> URL {
        let home = FileManager.default.homeDirectoryForCurrentUser
        return home
            .appendingPathComponent("Library/LaunchAgents", isDirectory: true)
            .appendingPathComponent("\(Self.launchAgentLabel).plist")
    }

    private func isAutoStartEnabled() -> Bool {
        return FileManager.default.fileExists(atPath: launchAgentURL().path)
    }

    private func setAutoStart(_ enabled: Bool) {
        let plistURL = launchAgentURL()
        if enabled {
            guard let execPath = Bundle.main.executablePath else { return }
            let dir = plistURL.deletingLastPathComponent()
            try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)

            let plist: [String: Any] = [
                "Label": Self.launchAgentLabel,
                "ProgramArguments": [execPath],
                "RunAtLoad": true,
                "KeepAlive": false
            ]
            if let data = try? PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0) {
                try? data.write(to: plistURL, options: .atomic)
            }
        } else {
            try? FileManager.default.removeItem(at: plistURL)
        }
    }

    private func openSettingsWindow(onSaved: ((LlmSettings) -> Void)?) {
        let controller = SettingsWindowController(
            current: llmSettings,
            isAutoStartEnabled: isAutoStartEnabled(),
            onSave: { [weak self] updated, autoStart in
                guard let self = self else { return }
                self.llmSettings = updated
                self.setAutoStart(autoStart)
                self.syncMenuBarVisibility()
                self.overlay.resetDisplayTimer()
                onSaved?(updated)
            },
            onQuit: {
                NSApp.terminate(nil)
            }
        )
        self.settingsWindowController = controller
        controller.showWindow(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    private func triggerTranslation() {
        guard let text = NSPasteboard.general.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines),
              !text.isEmpty else {
            return
        }

        let token = UUID()
        activeTranslationToken = token
        activeExplainToken = UUID()

        let isSingleWord = TranslationService.singleWordCandidate(from: text) != nil
        overlay.showLoading(sourceText: text, isSingleWord: isSingleWord)

        translator.translate(rawText: text) { [weak self] result in
            DispatchQueue.main.async {
                guard let self = self, self.activeTranslationToken == token else { return }
                self.overlay.showResult(result)
            }
        }
    }

    private func handleExplainRequested(_ translation: TranslationResult) {
        if !llmSettings.hasApiKey {
            openSettingsWindow { [weak self] updated in
                guard let self = self else { return }
                self.overlay.resetDisplayTimer()
                if updated.hasApiKey {
                    self.runExplanation(translation)
                }
            }
            return
        }

        runExplanation(translation)
    }

    private func runExplanation(_ translation: TranslationResult) {
        let token = UUID()
        activeExplainToken = token

        overlay.showExplanationLoading(providerLabel: llmSettings.provider)

        let settingsSnapshot = llmSettings
        llmService.explain(translation: translation, settings: settingsSnapshot) { [weak self] result in
            guard let self = self else { return }
            switch result {
            case .failure(let error):
                DispatchQueue.main.async {
                    guard self.activeExplainToken == token else { return }
                    self.overlay.showExplanationResult(error.localizedDescription, isError: true)
                }
            case .success(let explanation):
                if settingsSnapshot.translateExplanation && !explanation.isEmpty {
                    self.translator.translateTextToTurkish(explanation) { translated in
                        DispatchQueue.main.async {
                            guard self.activeExplainToken == token else { return }
                            self.overlay.showExplanationResult(translated, isError: false)
                        }
                    }
                } else {
                    DispatchQueue.main.async {
                        guard self.activeExplainToken == token else { return }
                        self.overlay.showExplanationResult(explanation, isError: false)
                    }
                }
            }
        }
    }
}
