import Cocoa

private extension NSColor {
    static func fromHex(_ hex: String, alpha: CGFloat = 1.0) -> NSColor {
        let cleaned = hex.trimmingCharacters(in: CharacterSet.alphanumerics.inverted)
        var rgb: UInt64 = 0
        Scanner(string: cleaned).scanHexInt64(&rgb)
        let r = CGFloat((rgb >> 16) & 0xFF) / 255.0
        let g = CGFloat((rgb >> 8) & 0xFF) / 255.0
        let b = CGFloat(rgb & 0xFF) / 255.0
        return NSColor(srgbRed: r, green: g, blue: b, alpha: alpha)
    }
}

private final class FlippedView: NSView {
    override var isFlipped: Bool { return true }
}

private final class OverlayPanel: NSPanel {
    var onEscape: (() -> Void)?

    override var canBecomeKey: Bool { return true }
    override var canBecomeMain: Bool { return false }

    override func cancelOperation(_ sender: Any?) {
        onEscape?()
    }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == 53 { // Escape
            onEscape?()
            return
        }
        super.keyDown(with: event)
    }
}

final class OverlayWindowController: NSObject {
    private static let minDisplaySecondsBeforeOutsideClose: TimeInterval = 5.0
    private static let minWidth: CGFloat = 340
    private static let maxWidth: CGFloat = 1000
    private static let minHeight: CGFloat = 200
    private static let maxHeight: CGFloat = 900
    private static let minZoom: CGFloat = 0.75
    private static let maxZoom: CGFloat = 1.60
    private static let zoomStep: CGFloat = 0.10

    var onExplainRequested: ((TranslationResult) -> Void)?
    var onSettingsRequested: (() -> Void)?

    private let panel: OverlayPanel
    private let cardView = NSView()
    private let headerView = NSView()
    private let sourceBadgeBox = NSView()
    private let sourceBadgeLabel = NSTextField(labelWithString: "TRANSLATING")
    private let langLabel = NSTextField(labelWithString: "")

    private let smallerBtn = NSButton()
    private let biggerBtn = NSButton()
    private let explainBtn = NSButton()
    private let copyBtn = NSButton()
    private let pinBtn = NSButton()
    private let settingsBtn = NSButton()
    private let closeBtn = NSButton()

    private let scrollView = NSScrollView()
    private let bodyStack = NSStackView()

    private let originalLabel = NSTextField(wrappingLabelWithString: "")
    private let emphasizedBanner = NSView()
    private let emphasizedBannerLabel = NSTextField(labelWithString: "")
    private let primaryContainer = NSView()
    private let primaryLabel = NSTextField(wrappingLabelWithString: "")
    private let noticeLabel = NSTextField(wrappingLabelWithString: "")

    private let meaningsDivider = NSView()
    private let meaningsHeader = NSTextField(labelWithString: "OTHER POSSIBLE MEANINGS")
    private let meaningsStack = NSStackView()

    private let explanationDivider = NSView()
    private let explanationHeader = NSTextField(labelWithString: "AI EXPLANATION")
    private let explanationContainer = NSView()
    private let explanationLabel = NSTextField(wrappingLabelWithString: "")

    private let hintLabel = NSTextField(labelWithString: "Esc to close • Click outside after 5s • Drag edges to resize")
    private let turengBtn = NSButton()

    private var globalClickMonitor: Any?
    private var shownAt: Date = .distantPast
    private var isPinned = false
    private var zoomScale: CGFloat = 1.0
    private var currentResult: TranslationResult?
    private var currentTranslation: String = ""
    private var currentTurengUrl: String?

    override init() {
        panel = OverlayPanel(
            contentRect: NSRect(x: 0, y: 0, width: 460, height: 280),
            styleMask: [.borderless, .resizable, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        super.init()

        panel.isFloatingPanel = true
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.isMovableByWindowBackground = true
        panel.minSize = NSSize(width: Self.minWidth, height: Self.minHeight)
        panel.maxSize = NSSize(width: Self.maxWidth, height: Self.maxHeight)
        panel.appearance = NSAppearance(named: .darkAqua)
        panel.onEscape = { [weak self] in self?.hideOverlay() }

        buildUI()
    }

    private func buildUI() {
        let root = NSView()
        root.wantsLayer = true
        panel.contentView = root

        cardView.wantsLayer = true
        cardView.layer?.backgroundColor = NSColor.fromHex("#1E1E2E", alpha: 0.96).cgColor
        cardView.layer?.cornerRadius = 12
        cardView.layer?.borderWidth = 1
        cardView.layer?.borderColor = NSColor.fromHex("#313244").cgColor
        cardView.layer?.masksToBounds = true
        cardView.translatesAutoresizingMaskIntoConstraints = false
        root.addSubview(cardView)

        NSLayoutConstraint.activate([
            cardView.topAnchor.constraint(equalTo: root.topAnchor),
            cardView.leadingAnchor.constraint(equalTo: root.leadingAnchor),
            cardView.trailingAnchor.constraint(equalTo: root.trailingAnchor),
            cardView.bottomAnchor.constraint(equalTo: root.bottomAnchor)
        ])

        // Header
        headerView.wantsLayer = true
        headerView.layer?.backgroundColor = NSColor.fromHex("#181825").cgColor
        headerView.translatesAutoresizingMaskIntoConstraints = false
        cardView.addSubview(headerView)

        sourceBadgeBox.wantsLayer = true
        sourceBadgeBox.layer?.backgroundColor = NSColor.fromHex("#89B4FA").cgColor
        sourceBadgeBox.layer?.cornerRadius = 4
        sourceBadgeBox.translatesAutoresizingMaskIntoConstraints = false
        headerView.addSubview(sourceBadgeBox)

        sourceBadgeLabel.font = .boldSystemFont(ofSize: 10.5)
        sourceBadgeLabel.textColor = NSColor.fromHex("#11111B")
        sourceBadgeLabel.translatesAutoresizingMaskIntoConstraints = false
        sourceBadgeBox.addSubview(sourceBadgeLabel)

        NSLayoutConstraint.activate([
            sourceBadgeLabel.topAnchor.constraint(equalTo: sourceBadgeBox.topAnchor, constant: 2),
            sourceBadgeLabel.bottomAnchor.constraint(equalTo: sourceBadgeBox.bottomAnchor, constant: -2),
            sourceBadgeLabel.leadingAnchor.constraint(equalTo: sourceBadgeBox.leadingAnchor, constant: 7),
            sourceBadgeLabel.trailingAnchor.constraint(equalTo: sourceBadgeBox.trailingAnchor, constant: -7)
        ])

        langLabel.font = .systemFont(ofSize: 11)
        langLabel.textColor = NSColor.fromHex("#A6ADC8")
        langLabel.lineBreakMode = .byTruncatingTail
        langLabel.translatesAutoresizingMaskIntoConstraints = false
        headerView.addSubview(langLabel)

        configureHeaderButton(smallerBtn, title: "−", tooltip: "Make popup smaller", action: #selector(makeSmaller))
        configureHeaderButton(biggerBtn, title: "+", tooltip: "Make popup bigger", action: #selector(makeBigger))
        configureHeaderButton(explainBtn, title: "Explain", tooltip: "Generate AI explanation", action: #selector(explainClicked))
        explainBtn.contentTintColor = NSColor.fromHex("#CBA6F7")
        explainBtn.isEnabled = false
        configureHeaderButton(copyBtn, title: "Copy", tooltip: "Copy translation", action: #selector(copyClicked))
        configureHeaderButton(pinBtn, title: "Pin", tooltip: "Keep overlay open", action: #selector(pinClicked))
        configureHeaderButton(settingsBtn, title: "⚙", tooltip: "Settings (API key, Auto-start, Menu bar icon)", action: #selector(settingsClicked))
        configureHeaderButton(closeBtn, title: "✕", tooltip: "Close (Esc)", action: #selector(closeClicked))

        let buttonStack = NSStackView(views: [smallerBtn, biggerBtn, explainBtn, copyBtn, pinBtn, settingsBtn, closeBtn])
        buttonStack.orientation = .horizontal
        buttonStack.spacing = 4
        buttonStack.translatesAutoresizingMaskIntoConstraints = false
        headerView.addSubview(buttonStack)

        NSLayoutConstraint.activate([
            headerView.topAnchor.constraint(equalTo: cardView.topAnchor),
            headerView.leadingAnchor.constraint(equalTo: cardView.leadingAnchor),
            headerView.trailingAnchor.constraint(equalTo: cardView.trailingAnchor),
            headerView.heightAnchor.constraint(equalToConstant: 38),

            sourceBadgeBox.leadingAnchor.constraint(equalTo: headerView.leadingAnchor, constant: 12),
            sourceBadgeBox.centerYAnchor.constraint(equalTo: headerView.centerYAnchor),

            langLabel.leadingAnchor.constraint(equalTo: sourceBadgeBox.trailingAnchor, constant: 8),
            langLabel.trailingAnchor.constraint(lessThanOrEqualTo: buttonStack.leadingAnchor, constant: -6),
            langLabel.centerYAnchor.constraint(equalTo: headerView.centerYAnchor),

            buttonStack.trailingAnchor.constraint(equalTo: headerView.trailingAnchor, constant: -10),
            buttonStack.centerYAnchor.constraint(equalTo: headerView.centerYAnchor)
        ])

        // Footer
        let footerView = NSView()
        footerView.translatesAutoresizingMaskIntoConstraints = false
        cardView.addSubview(footerView)

        hintLabel.font = .systemFont(ofSize: 10)
        hintLabel.textColor = NSColor.fromHex("#6C7086")
        hintLabel.lineBreakMode = .byTruncatingTail
        hintLabel.translatesAutoresizingMaskIntoConstraints = false
        footerView.addSubview(hintLabel)

        turengBtn.title = "Open on Tureng ↗"
        turengBtn.isBordered = false
        turengBtn.font = .systemFont(ofSize: 11, weight: .semibold)
        turengBtn.contentTintColor = NSColor.fromHex("#89B4FA")
        turengBtn.target = self
        turengBtn.action = #selector(openTurengClicked)
        turengBtn.isHidden = true
        turengBtn.translatesAutoresizingMaskIntoConstraints = false
        footerView.addSubview(turengBtn)

        NSLayoutConstraint.activate([
            footerView.leadingAnchor.constraint(equalTo: cardView.leadingAnchor, constant: 14),
            footerView.trailingAnchor.constraint(equalTo: cardView.trailingAnchor, constant: -14),
            footerView.bottomAnchor.constraint(equalTo: cardView.bottomAnchor, constant: -8),
            footerView.heightAnchor.constraint(equalToConstant: 22),

            hintLabel.leadingAnchor.constraint(equalTo: footerView.leadingAnchor),
            hintLabel.trailingAnchor.constraint(lessThanOrEqualTo: turengBtn.leadingAnchor, constant: -8),
            hintLabel.centerYAnchor.constraint(equalTo: footerView.centerYAnchor),

            turengBtn.trailingAnchor.constraint(equalTo: footerView.trailingAnchor),
            turengBtn.centerYAnchor.constraint(equalTo: footerView.centerYAnchor)
        ])

        // Scrollable Body
        scrollView.hasVerticalScroller = true
        scrollView.hasHorizontalScroller = false
        scrollView.drawsBackground = false
        scrollView.borderType = .noBorder
        scrollView.translatesAutoresizingMaskIntoConstraints = false
        cardView.addSubview(scrollView)

        NSLayoutConstraint.activate([
            scrollView.topAnchor.constraint(equalTo: headerView.bottomAnchor, constant: 8),
            scrollView.leadingAnchor.constraint(equalTo: cardView.leadingAnchor, constant: 14),
            scrollView.trailingAnchor.constraint(equalTo: cardView.trailingAnchor, constant: -14),
            scrollView.bottomAnchor.constraint(equalTo: footerView.topAnchor, constant: -6)
        ])

        let docView = FlippedView()
        docView.translatesAutoresizingMaskIntoConstraints = false
        scrollView.documentView = docView

        bodyStack.orientation = .vertical
        bodyStack.alignment = .leading
        bodyStack.spacing = 6
        bodyStack.translatesAutoresizingMaskIntoConstraints = false
        docView.addSubview(bodyStack)

        NSLayoutConstraint.activate([
            docView.widthAnchor.constraint(equalTo: scrollView.contentView.widthAnchor),
            bodyStack.topAnchor.constraint(equalTo: docView.topAnchor, constant: 2),
            bodyStack.leadingAnchor.constraint(equalTo: docView.leadingAnchor),
            bodyStack.trailingAnchor.constraint(equalTo: docView.trailingAnchor),
            bodyStack.bottomAnchor.constraint(equalTo: docView.bottomAnchor, constant: -6)
        ])

        // Original text
        originalLabel.textColor = NSColor.fromHex("#A6ADC8")
        originalLabel.isSelectable = true
        bodyStack.addArrangedSubview(originalLabel)
        originalLabel.widthAnchor.constraint(equalTo: bodyStack.widthAnchor).isActive = true

        // Emphasized category banner
        emphasizedBanner.wantsLayer = true
        emphasizedBanner.layer?.backgroundColor = NSColor.fromHex("#1B332A").cgColor
        emphasizedBanner.layer?.borderColor = NSColor.fromHex("#A6E3A1").cgColor
        emphasizedBanner.layer?.borderWidth = 1
        emphasizedBanner.layer?.cornerRadius = 5
        emphasizedBanner.isHidden = true
        emphasizedBannerLabel.textColor = NSColor.fromHex("#A6E3A1")
        emphasizedBannerLabel.translatesAutoresizingMaskIntoConstraints = false
        emphasizedBanner.addSubview(emphasizedBannerLabel)
        NSLayoutConstraint.activate([
            emphasizedBannerLabel.topAnchor.constraint(equalTo: emphasizedBanner.topAnchor, constant: 3),
            emphasizedBannerLabel.bottomAnchor.constraint(equalTo: emphasizedBanner.bottomAnchor, constant: -3),
            emphasizedBannerLabel.leadingAnchor.constraint(equalTo: emphasizedBanner.leadingAnchor, constant: 8),
            emphasizedBannerLabel.trailingAnchor.constraint(equalTo: emphasizedBanner.trailingAnchor, constant: -8)
        ])
        bodyStack.addArrangedSubview(emphasizedBanner)

        // Primary translation container
        primaryContainer.wantsLayer = true
        primaryContainer.layer?.cornerRadius = 6
        primaryLabel.isSelectable = true
        primaryLabel.textColor = .white
        primaryLabel.translatesAutoresizingMaskIntoConstraints = false
        primaryContainer.addSubview(primaryLabel)
        NSLayoutConstraint.activate([
            primaryLabel.topAnchor.constraint(equalTo: primaryContainer.topAnchor, constant: 4),
            primaryLabel.bottomAnchor.constraint(equalTo: primaryContainer.bottomAnchor, constant: -4),
            primaryLabel.leadingAnchor.constraint(equalTo: primaryContainer.leadingAnchor, constant: 6),
            primaryLabel.trailingAnchor.constraint(equalTo: primaryContainer.trailingAnchor, constant: -6)
        ])
        bodyStack.addArrangedSubview(primaryContainer)
        primaryContainer.widthAnchor.constraint(equalTo: bodyStack.widthAnchor).isActive = true

        // Notice
        noticeLabel.textColor = NSColor.fromHex("#F9E2AF")
        noticeLabel.isHidden = true
        bodyStack.addArrangedSubview(noticeLabel)
        noticeLabel.widthAnchor.constraint(equalTo: bodyStack.widthAnchor).isActive = true

        // Meanings section
        meaningsDivider.wantsLayer = true
        meaningsDivider.layer?.backgroundColor = NSColor.fromHex("#313244").cgColor
        meaningsDivider.heightAnchor.constraint(equalToConstant: 1).isActive = true
        meaningsDivider.isHidden = true
        bodyStack.addArrangedSubview(meaningsDivider)
        meaningsDivider.widthAnchor.constraint(equalTo: bodyStack.widthAnchor).isActive = true

        meaningsHeader.textColor = NSColor.fromHex("#6C7086")
        meaningsHeader.isHidden = true
        bodyStack.addArrangedSubview(meaningsHeader)

        meaningsStack.orientation = .vertical
        meaningsStack.alignment = .leading
        meaningsStack.spacing = 4
        bodyStack.addArrangedSubview(meaningsStack)
        meaningsStack.widthAnchor.constraint(equalTo: bodyStack.widthAnchor).isActive = true

        // Explanation section
        explanationDivider.wantsLayer = true
        explanationDivider.layer?.backgroundColor = NSColor.fromHex("#313244").cgColor
        explanationDivider.heightAnchor.constraint(equalToConstant: 1).isActive = true
        explanationDivider.isHidden = true
        bodyStack.addArrangedSubview(explanationDivider)
        explanationDivider.widthAnchor.constraint(equalTo: bodyStack.widthAnchor).isActive = true

        explanationHeader.textColor = NSColor.fromHex("#CBA6F7")
        explanationHeader.isHidden = true
        bodyStack.addArrangedSubview(explanationHeader)

        explanationContainer.wantsLayer = true
        explanationContainer.layer?.backgroundColor = NSColor.fromHex("#242238").cgColor
        explanationContainer.layer?.borderColor = NSColor.fromHex("#6C5B9E").cgColor
        explanationContainer.layer?.borderWidth = 1
        explanationContainer.layer?.cornerRadius = 6
        explanationContainer.isHidden = true
        explanationLabel.isSelectable = true
        explanationLabel.textColor = NSColor.fromHex("#CDD6F4")
        explanationLabel.translatesAutoresizingMaskIntoConstraints = false
        explanationContainer.addSubview(explanationLabel)
        NSLayoutConstraint.activate([
            explanationLabel.topAnchor.constraint(equalTo: explanationContainer.topAnchor, constant: 7),
            explanationLabel.bottomAnchor.constraint(equalTo: explanationContainer.bottomAnchor, constant: -7),
            explanationLabel.leadingAnchor.constraint(equalTo: explanationContainer.leadingAnchor, constant: 9),
            explanationLabel.trailingAnchor.constraint(equalTo: explanationContainer.trailingAnchor, constant: -9)
        ])
        bodyStack.addArrangedSubview(explanationContainer)
        explanationContainer.widthAnchor.constraint(equalTo: bodyStack.widthAnchor).isActive = true

        applyZoomFonts()
    }

    private func configureHeaderButton(_ btn: NSButton, title: String, tooltip: String, action: Selector) {
        btn.title = title
        btn.toolTip = tooltip
        btn.bezelStyle = .recessed
        btn.isBordered = true
        btn.font = .systemFont(ofSize: 11, weight: .medium)
        btn.target = self
        btn.action = action
    }

    private func applyZoomFonts() {
        let s = zoomScale
        originalLabel.font = .systemFont(ofSize: 12 * s)
        emphasizedBannerLabel.font = .boldSystemFont(ofSize: 11 * s)
        let isEmph = currentResult?.hasEmphasizedCategory == true
        primaryLabel.font = .systemFont(ofSize: (isEmph ? 19 : 17) * s, weight: isEmph ? .bold : .semibold)
        noticeLabel.font = .systemFont(ofSize: 11 * s)
        meaningsHeader.font = .boldSystemFont(ofSize: 10.5 * s)
        explanationHeader.font = .boldSystemFont(ofSize: 10.5 * s)
        explanationLabel.font = .systemFont(ofSize: 12.5 * s)

        if let res = currentResult {
            rebuildMeaningsUI(result: res)
        }
    }

    private func applyEmphasisStyling(_ emphasized: Bool) {
        if emphasized {
            cardView.layer?.borderColor = NSColor.fromHex("#A6E3A1").cgColor
            cardView.layer?.borderWidth = 2
            primaryContainer.layer?.backgroundColor = NSColor.fromHex("#1D332B").cgColor
            primaryContainer.layer?.borderColor = NSColor.fromHex("#A6E3A1").cgColor
            primaryContainer.layer?.borderWidth = 1
            primaryLabel.textColor = NSColor.fromHex("#E8FFF0")
        } else {
            cardView.layer?.borderColor = NSColor.fromHex("#313244").cgColor
            cardView.layer?.borderWidth = 1
            primaryContainer.layer?.backgroundColor = NSColor.clear.cgColor
            primaryContainer.layer?.borderColor = NSColor.clear.cgColor
            primaryContainer.layer?.borderWidth = 0
            primaryLabel.textColor = .white
        }
        applyZoomFonts()
    }

    func showLoading(sourceText: String, isSingleWord: Bool) {
        currentResult = nil
        currentTranslation = ""
        currentTurengUrl = nil
        shownAt = Date()

        copyBtn.title = "Copy"
        explainBtn.title = "Explain"
        explainBtn.isEnabled = false

        applyEmphasisStyling(false)
        emphasizedBanner.isHidden = true
        hideExplanationPanel()

        sourceBadgeLabel.stringValue = isSingleWord ? "TURENG" : "GOOGLE TRANSLATE"
        sourceBadgeBox.layer?.backgroundColor = NSColor.fromHex(isSingleWord ? "#FAB387" : "#89B4FA").cgColor
        langLabel.stringValue = "Translating..."
        originalLabel.stringValue = sourceText.count > 180 ? String(sourceText.prefix(180)) + "..." : sourceText
        primaryLabel.stringValue = "Translating to Turkish..."
        primaryLabel.textColor = NSColor.fromHex("#A6ADC8")

        noticeLabel.isHidden = true
        meaningsDivider.isHidden = true
        meaningsHeader.isHidden = true
        clearMeaningsStack()
        turengBtn.isHidden = true

        positionNearCursor()
        panel.orderFrontRegardless()
        panel.makeKey()
        installGlobalClickMonitor()
    }

    func showResult(_ result: TranslationResult) {
        copyBtn.title = "Copy"

        if let err = result.errorMessage, !err.isEmpty {
            currentResult = nil
            explainBtn.isEnabled = false
            applyEmphasisStyling(false)
            emphasizedBanner.isHidden = true
            hideExplanationPanel()
            sourceBadgeLabel.stringValue = "ERROR"
            sourceBadgeBox.layer?.backgroundColor = NSColor.fromHex("#F38BA8").cgColor
            langLabel.stringValue = ""
            originalLabel.stringValue = result.originalText
            primaryLabel.stringValue = err
            primaryLabel.textColor = NSColor.fromHex("#F38BA8")
            noticeLabel.isHidden = true
            meaningsDivider.isHidden = true
            meaningsHeader.isHidden = true
            clearMeaningsStack()
            turengBtn.isHidden = true
            return
        }

        currentResult = result
        currentTranslation = result.primaryTranslation
        currentTurengUrl = result.turengUrl
        explainBtn.title = "Explain"
        explainBtn.isEnabled = true

        let isEmph = result.hasEmphasizedCategory
        applyEmphasisStyling(isEmph)

        if isEmph {
            emphasizedBannerLabel.stringValue = "★  " + result.emphasizedCategories.joined(separator: "  •  ").uppercased()
            emphasizedBanner.isHidden = false
        } else {
            emphasizedBanner.isHidden = true
        }

        sourceBadgeLabel.stringValue = result.sourceLabel.isEmpty ? "TRANSLATION" : result.sourceLabel
        if isEmph {
            sourceBadgeBox.layer?.backgroundColor = NSColor.fromHex("#A6E3A1").cgColor
        } else if result.sourceLabel.caseInsensitiveCompare("TURENG") == .orderedSame {
            sourceBadgeBox.layer?.backgroundColor = NSColor.fromHex("#FAB387").cgColor
        } else if result.isSingleWord {
            sourceBadgeBox.layer?.backgroundColor = NSColor.fromHex("#94E2D5").cgColor
        } else {
            sourceBadgeBox.layer?.backgroundColor = NSColor.fromHex("#89B4FA").cgColor
        }

        langLabel.stringValue = result.detectedLanguage
        let orig = result.originalText
        originalLabel.stringValue = orig.count > 200 ? String(orig.prefix(200)) + "..." : orig
        primaryLabel.stringValue = result.primaryTranslation

        if let notice = result.notice, !notice.isEmpty {
            noticeLabel.stringValue = notice
            noticeLabel.isHidden = false
        } else {
            noticeLabel.isHidden = true
        }

        rebuildMeaningsUI(result: result)

        if let url = result.turengUrl, !url.isEmpty {
            turengBtn.isHidden = false
        } else {
            turengBtn.isHidden = true
        }

        // Adjust height smoothly for single-word vs multi-word if still default compact size
        if result.isSingleWord && !result.otherMeanings.isEmpty && panel.frame.height < 360 {
            var frame = panel.frame
            let delta = 380 - frame.height
            frame.size.height = 380
            frame.origin.y -= delta
            panel.setFrame(frame, display: true)
            clampToScreen()
        }
    }

    private func clearMeaningsStack() {
        for view in meaningsStack.arrangedSubviews {
            meaningsStack.removeArrangedSubview(view)
            view.removeFromSuperview()
        }
    }

    private func rebuildMeaningsUI(result: TranslationResult) {
        clearMeaningsStack()
        guard result.isSingleWord && !result.otherMeanings.isEmpty else {
            meaningsDivider.isHidden = true
            meaningsHeader.isHidden = true
            return
        }

        let s = zoomScale
        for group in result.otherMeanings {
            let groupStack = NSStackView()
            groupStack.orientation = .vertical
            groupStack.alignment = .leading
            groupStack.spacing = 2

            let catLbl = NSTextField(labelWithString: group.isEmphasized ? "★ \(group.category)" : group.category)
            catLbl.font = .boldSystemFont(ofSize: (group.isEmphasized ? 12 : 11.5) * s)
            catLbl.textColor = NSColor.fromHex(group.isEmphasized ? "#A6E3A1" : "#CBA6F7")
            groupStack.addArrangedSubview(catLbl)

            for entry in group.entries {
                let text = entry.detail.isEmpty ? "• \(entry.meaning)" : "• \(entry.meaning)  (\(entry.detail))"
                let entryLbl = NSTextField(wrappingLabelWithString: text)
                entryLbl.isSelectable = true
                entryLbl.font = .systemFont(ofSize: (group.isEmphasized ? 13 : 12.5) * s, weight: group.isEmphasized ? .semibold : .regular)
                entryLbl.textColor = NSColor.fromHex(group.isEmphasized ? "#E8FFF0" : "#CDD6F4")
                groupStack.addArrangedSubview(entryLbl)
                entryLbl.widthAnchor.constraint(equalTo: groupStack.widthAnchor).isActive = true
            }

            if group.isEmphasized {
                let card = NSView()
                card.wantsLayer = true
                card.layer?.backgroundColor = NSColor.fromHex("#1D332B").cgColor
                card.layer?.borderColor = NSColor.fromHex("#A6E3A1").cgColor
                card.layer?.borderWidth = 1
                card.layer?.cornerRadius = 5
                groupStack.translatesAutoresizingMaskIntoConstraints = false
                card.addSubview(groupStack)
                NSLayoutConstraint.activate([
                    groupStack.topAnchor.constraint(equalTo: card.topAnchor, constant: 6),
                    groupStack.bottomAnchor.constraint(equalTo: card.bottomAnchor, constant: -6),
                    groupStack.leadingAnchor.constraint(equalTo: card.leadingAnchor, constant: 8),
                    groupStack.trailingAnchor.constraint(equalTo: card.trailingAnchor, constant: -8)
                ])
                meaningsStack.addArrangedSubview(card)
                card.widthAnchor.constraint(equalTo: meaningsStack.widthAnchor).isActive = true
            } else {
                meaningsStack.addArrangedSubview(groupStack)
                groupStack.widthAnchor.constraint(equalTo: meaningsStack.widthAnchor).isActive = true
            }
        }

        meaningsDivider.isHidden = false
        meaningsHeader.isHidden = false
    }

    func showExplanationLoading(providerLabel: String) {
        shownAt = Date()
        explainBtn.isEnabled = false
        explainBtn.title = "..."

        explanationHeader.stringValue = providerLabel.isEmpty ? "AI EXPLANATION" : "AI EXPLANATION • \(providerLabel.uppercased())"
        explanationLabel.stringValue = "Generating explanation..."
        explanationLabel.textColor = NSColor.fromHex("#A6ADC8")
        explanationDivider.isHidden = false
        explanationHeader.isHidden = false
        explanationContainer.isHidden = false
    }

    func showExplanationResult(_ text: String, isError: Bool) {
        shownAt = Date()
        explainBtn.isEnabled = currentResult != nil
        explainBtn.title = "Explain"

        explanationLabel.stringValue = text
        explanationLabel.textColor = NSColor.fromHex(isError ? "#F38BA8" : "#CDD6F4")
        explanationDivider.isHidden = false
        explanationHeader.isHidden = false
        explanationContainer.isHidden = false

        if panel.frame.height < 420 {
            var frame = panel.frame
            let delta = 440 - frame.height
            frame.size.height = 440
            frame.origin.y -= delta
            panel.setFrame(frame, display: true)
            clampToScreen()
        }
    }

    private func hideExplanationPanel() {
        explanationDivider.isHidden = true
        explanationHeader.isHidden = true
        explanationContainer.isHidden = true
        explanationLabel.stringValue = ""
    }

    func resetDisplayTimer() {
        shownAt = Date()
    }

    private func installGlobalClickMonitor() {
        if globalClickMonitor != nil { return }
        globalClickMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown, .otherMouseDown]) { [weak self] _ in
            guard let self = self, self.panel.isVisible, !self.isPinned else { return }
            guard Date().timeIntervalSince(self.shownAt) >= Self.minDisplaySecondsBeforeOutsideClose else { return }
            let clickLoc = NSEvent.mouseLocation
            if !self.panel.frame.contains(clickLoc) {
                DispatchQueue.main.async {
                    self.hideOverlay()
                }
            }
        }
    }

    private func removeGlobalClickMonitor() {
        if let monitor = globalClickMonitor {
            NSEvent.removeMonitor(monitor)
            globalClickMonitor = nil
        }
    }

    private func positionNearCursor() {
        let mouse = NSEvent.mouseLocation
        let screen = NSScreen.screens.first(where: { $0.frame.contains(mouse) }) ?? NSScreen.main
        let visible = screen?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 800)

        var frame = panel.frame
        frame.origin.x = mouse.x + 14
        frame.origin.y = mouse.y - frame.height - 14

        if frame.maxX > visible.maxX - 8 { frame.origin.x = visible.maxX - frame.width - 8 }
        if frame.minX < visible.minX + 8 { frame.origin.x = visible.minX + 8 }
        if frame.minY < visible.minY + 8 { frame.origin.y = mouse.y + 16 }
        if frame.maxY > visible.maxY - 8 { frame.origin.y = visible.maxY - frame.height - 8 }

        panel.setFrame(frame, display: true)
    }

    private func clampToScreen() {
        let mouse = NSEvent.mouseLocation
        let screen = NSScreen.screens.first(where: { $0.frame.contains(mouse) }) ?? NSScreen.main
        let visible = screen?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 800)

        var frame = panel.frame
        if frame.maxX > visible.maxX - 8 { frame.origin.x = visible.maxX - frame.width - 8 }
        if frame.minX < visible.minX + 8 { frame.origin.x = visible.minX + 8 }
        if frame.minY < visible.minY + 8 { frame.origin.y = visible.minY + 8 }
        if frame.maxY > visible.maxY - 8 { frame.origin.y = visible.maxY - frame.height - 8 }
        panel.setFrame(frame, display: true)
    }

    @objc private func makeSmaller() {
        adjustSize(direction: -1)
    }

    @objc private func makeBigger() {
        adjustSize(direction: 1)
    }

    private func adjustSize(direction: CGFloat) {
        shownAt = Date()
        let nextZoom = max(Self.minZoom, min(Self.maxZoom, zoomScale + direction * Self.zoomStep))
        guard abs(nextZoom - zoomScale) > 0.001 else { return }
        zoomScale = nextZoom

        var frame = panel.frame
        let newW = max(Self.minWidth, min(Self.maxWidth, frame.width + direction * 45))
        let newH = max(Self.minHeight, min(Self.maxHeight, frame.height + direction * 40))
        let deltaH = newH - frame.height
        frame.size.width = newW
        frame.size.height = newH
        frame.origin.y -= deltaH
        panel.setFrame(frame, display: true)

        applyZoomFonts()
        clampToScreen()
    }

    @objc private func explainClicked() {
        guard let res = currentResult else { return }
        shownAt = Date()
        onExplainRequested?(res)
    }

    @objc private func copyClicked() {
        guard !currentTranslation.isEmpty else { return }
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(currentTranslation, forType: .string)
        copyBtn.title = "Copied!"
    }

    @objc private func pinClicked() {
        isPinned.toggle()
        pinBtn.title = isPinned ? "Pinned" : "Pin"
    }

    @objc private func settingsClicked() {
        shownAt = Date()
        onSettingsRequested?()
    }

    @objc private func closeClicked() {
        hideOverlay()
    }

    @objc private func openTurengClicked() {
        guard let urlStr = currentTurengUrl, let url = URL(string: urlStr) else { return }
        NSWorkspace.shared.open(url)
    }

    func hideOverlay() {
        removeGlobalClickMonitor()
        isPinned = false
        pinBtn.title = "Pin"
        panel.orderOut(nil)
    }

    deinit {
        removeGlobalClickMonitor()
    }
}
