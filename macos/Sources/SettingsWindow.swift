import Cocoa

final class SettingsWindowController: NSWindowController {
    private let providerPopup = NSPopUpButton()
    private let apiKeyField = NSSecureTextField()
    private let apiKeyVisibleField = NSTextField()
    private let showKeyCheckbox = NSButton(checkboxWithTitle: "Show API key", target: nil, action: nil)
    private let modelField = NSTextField()
    private let endpointLabel = NSTextField(labelWithString: "Custom Chat Completions URL")
    private let endpointField = NSTextField()
    private let inputModePopup = NSPopUpButton()
    private let translateExpCheckbox = NSButton(checkboxWithTitle: "Translate LLM explanation into Turkish", target: nil, action: nil)

    private var onSave: ((LlmSettings) -> Void)?

    init(current: LlmSettings, onSave: @escaping (LlmSettings) -> Void) {
        self.onSave = onSave

        let win = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 440, height: 420),
            styleMask: [.titled, .closable],
            backing: .buffered,
            defer: false
        )
        win.title = "QuickTranslate TR — LLM API Settings"
        win.appearance = NSAppearance(named: .darkAqua)
        win.level = .floating
        win.center()

        super.init(window: win)
        setupUI(current: current)
    }

    required init?(coder: NSCoder) {
        fatalError("init(coder:) not supported")
    }

    private func setupUI(current: LlmSettings) {
        guard let contentView = window?.contentView else { return }

        let stack = NSStackView()
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 8
        stack.translatesAutoresizingMaskIntoConstraints = false
        contentView.addSubview(stack)

        NSLayoutConstraint.activate([
            stack.topAnchor.constraint(equalTo: contentView.topAnchor, constant: 18),
            stack.leadingAnchor.constraint(equalTo: contentView.leadingAnchor, constant: 18),
            stack.trailingAnchor.constraint(equalTo: contentView.trailingAnchor, constant: -18),
            stack.bottomAnchor.constraint(lessThanOrEqualTo: contentView.bottomAnchor, constant: -18)
        ])

        let title = NSTextField(labelWithString: "LLM API Configuration")
        title.font = .boldSystemFont(ofSize: 16)
        stack.addArrangedSubview(title)

        let subtitle = NSTextField(labelWithString: "Used when you press the Explain button in the overlay.")
        subtitle.font = .systemFont(ofSize: 11.5)
        subtitle.textColor = .secondaryLabelColor
        stack.addArrangedSubview(subtitle)

        // Provider
        stack.addArrangedSubview(makeLabel("Provider"))
        providerPopup.addItems(withTitles: ["Gemini", "OpenAI", "Anthropic", "OpenAI-Compatible"])
        providerPopup.selectItem(withTitle: current.provider)
        if providerPopup.selectedItem == nil { providerPopup.selectItem(at: 0) }
        providerPopup.target = self
        providerPopup.action = #selector(providerChanged)
        providerPopup.widthAnchor.constraint(equalToConstant: 404).isActive = true
        stack.addArrangedSubview(providerPopup)

        // API Key
        stack.addArrangedSubview(makeLabel("API Key"))
        apiKeyField.stringValue = current.apiKey
        apiKeyField.widthAnchor.constraint(equalToConstant: 404).isActive = true
        stack.addArrangedSubview(apiKeyField)

        apiKeyVisibleField.stringValue = current.apiKey
        apiKeyVisibleField.isHidden = true
        apiKeyVisibleField.widthAnchor.constraint(equalToConstant: 404).isActive = true
        stack.addArrangedSubview(apiKeyVisibleField)

        showKeyCheckbox.target = self
        showKeyCheckbox.action = #selector(toggleShowKey)
        stack.addArrangedSubview(showKeyCheckbox)

        // Model
        stack.addArrangedSubview(makeLabel("Model"))
        modelField.stringValue = current.model.isEmpty ? LlmSettings.defaultModel(for: current.provider) : current.model
        modelField.widthAnchor.constraint(equalToConstant: 404).isActive = true
        stack.addArrangedSubview(modelField)

        // Custom Endpoint
        endpointLabel.font = .systemFont(ofSize: 12, weight: .semibold)
        endpointField.stringValue = current.customEndpoint.isEmpty
            ? "https://openrouter.ai/api/v1/chat/completions"
            : current.customEndpoint
        endpointField.widthAnchor.constraint(equalToConstant: 404).isActive = true
        stack.addArrangedSubview(endpointLabel)
        stack.addArrangedSubview(endpointField)

        // Text sent to LLM
        stack.addArrangedSubview(makeLabel("Text Sent to LLM"))
        inputModePopup.addItems(withTitles: ["Original text (Recommended)", "Translated text (Turkish)"])
        inputModePopup.selectItem(at: current.sendOriginalText ? 0 : 1)
        inputModePopup.widthAnchor.constraint(equalToConstant: 404).isActive = true
        stack.addArrangedSubview(inputModePopup)

        translateExpCheckbox.state = current.translateExplanation ? .on : .off
        stack.addArrangedSubview(translateExpCheckbox)

        // Buttons
        let btnRow = NSStackView()
        btnRow.orientation = .horizontal
        btnRow.spacing = 8
        btnRow.translatesAutoresizingMaskIntoConstraints = false

        let spacer = NSView()
        spacer.setContentHuggingPriority(.defaultLow, for: .horizontal)

        let cancelBtn = NSButton(title: "Cancel", target: self, action: #selector(cancelClicked))
        cancelBtn.keyEquivalent = "\u{1b}"

        let saveBtn = NSButton(title: "Save", target: self, action: #selector(saveClicked))
        saveBtn.keyEquivalent = "\r"
        saveBtn.bezelStyle = .rounded

        btnRow.addArrangedSubview(spacer)
        btnRow.addArrangedSubview(cancelBtn)
        btnRow.addArrangedSubview(saveBtn)
        btnRow.widthAnchor.constraint(equalToConstant: 404).isActive = true
        stack.addArrangedSubview(btnRow)

        updateEndpointVisibility()
    }

    private func makeLabel(_ text: String) -> NSTextField {
        let lbl = NSTextField(labelWithString: text)
        lbl.font = .systemFont(ofSize: 12, weight: .semibold)
        return lbl
    }

    @objc private func providerChanged() {
        let selected = providerPopup.titleOfSelectedItem ?? "Gemini"
        modelField.stringValue = LlmSettings.defaultModel(for: selected)
        updateEndpointVisibility()
    }

    private func updateEndpointVisibility() {
        let isCustom = (providerPopup.titleOfSelectedItem ?? "").lowercased() == "openai-compatible"
        endpointLabel.isHidden = !isCustom
        endpointField.isHidden = !isCustom
    }

    @objc private func toggleShowKey() {
        let show = showKeyCheckbox.state == .on
        if show {
            apiKeyVisibleField.stringValue = apiKeyField.stringValue
            apiKeyField.isHidden = true
            apiKeyVisibleField.isHidden = false
        } else {
            apiKeyField.stringValue = apiKeyVisibleField.stringValue
            apiKeyVisibleField.isHidden = true
            apiKeyField.isHidden = false
        }
    }

    @objc private func cancelClicked() {
        window?.close()
    }

    @objc private func saveClicked() {
        let provider = providerPopup.titleOfSelectedItem ?? "Gemini"
        let apiKey = (showKeyCheckbox.state == .on ? apiKeyVisibleField.stringValue : apiKeyField.stringValue)
            .trimmingCharacters(in: .whitespacesAndNewlines)
        let model = modelField.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)

        let updated = LlmSettings(
            provider: provider,
            apiKey: apiKey,
            model: model.isEmpty ? LlmSettings.defaultModel(for: provider) : model,
            customEndpoint: endpointField.stringValue.trimmingCharacters(in: .whitespacesAndNewlines),
            sendOriginalText: inputModePopup.indexOfSelectedItem == 0,
            translateExplanation: translateExpCheckbox.state == .on
        )
        updated.save()
        onSave?(updated)
        window?.close()
    }
}
