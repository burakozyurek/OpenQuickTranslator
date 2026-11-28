import Cocoa

final class AppDelegate: NSObject, NSApplicationDelegate {
    private let translator = TranslationService()
    private let llmService = LlmService()
    private let keyboardMonitor = KeyboardMonitor()
    private lazy var overlay = OverlayWindowController()

    private var llmSettings = LlmSettings.load()
    private var settingsWindowController: SettingsWindowController?
    private var statusItem: NSStatusItem?
    private var activeTranslationToken = UUID()
    private var activeExplainToken = UUID()

    func applicationDidFinishLaunching(_ notification: Notification) {
        setupMenuBar()

        overlay.onExplainRequested = { [weak self] translation in
            self?.handleExplainRequested(translation)
        }

        let trusted = KeyboardMonitor.ensureAccessibilityPermission(prompt: true)
        keyboardMonitor.onDoubleCopyPressed = { [weak self] in
            // Wait briefly for the active app to finish writing the copied selection to NSPasteboard
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.11) {
                self?.triggerTranslation()
            }
        }

        if trusted {
            keyboardMonitor.start()
        } else {
            // Retry starting once the user grants Accessibility permission
            Timer.scheduledTimer(withTimeInterval: 2.0, repeats: true) { [weak self] timer in
                if KeyboardMonitor.ensureAccessibilityPermission(prompt: false) {
                    self?.keyboardMonitor.start()
                    timer.invalidate()
                }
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
        menu.addItem(.separator())

        let translateItem = NSMenuItem(title: "Translate Clipboard Now", action: #selector(translateClipboardMenuClicked), keyEquivalent: "t")
        translateItem.target = self
        menu.addItem(translateItem)

        let settingsItem = NSMenuItem(title: "LLM API Settings...", action: #selector(openSettingsMenuClicked), keyEquivalent: ",")
        settingsItem.target = self
        menu.addItem(settingsItem)

        let accessItem = NSMenuItem(title: "Open Accessibility Settings...", action: #selector(openAccessibilitySettings), keyEquivalent: "")
        accessItem.target = self
        menu.addItem(accessItem)

        menu.addItem(.separator())

        let quitItem = NSMenuItem(title: "Quit", action: #selector(quitClicked), keyEquivalent: "q")
        quitItem.target = self
        menu.addItem(quitItem)

        item.menu = menu
        self.statusItem = item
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

    @objc private func quitClicked() {
        NSApp.terminate(nil)
    }

    private func openSettingsWindow(onSaved: ((LlmSettings) -> Void)?) {
        let controller = SettingsWindowController(current: llmSettings) { [weak self] updated in
            self?.llmSettings = updated
            onSaved?(updated)
        }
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
        activeExplainToken = UUID() // cancel any previous explanation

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
