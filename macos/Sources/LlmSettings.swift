import Foundation

struct LlmSettings: Codable {
    var provider: String
    var apiKey: String
    var model: String
    var customEndpoint: String
    var sendOriginalText: Bool
    var translateExplanation: Bool
    var hideMenuBarIcon: Bool
    var showStartupNotification: Bool

    init(
        provider: String = "Gemini",
        apiKey: String = "",
        model: String = LlmSettings.defaultModel(for: "Gemini"),
        customEndpoint: String = "",
        sendOriginalText: Bool = true,
        translateExplanation: Bool = true,
        hideMenuBarIcon: Bool = false,
        showStartupNotification: Bool = true
    ) {
        self.provider = provider
        self.apiKey = apiKey
        self.model = model
        self.customEndpoint = customEndpoint
        self.sendOriginalText = sendOriginalText
        self.translateExplanation = translateExplanation
        self.hideMenuBarIcon = hideMenuBarIcon
        self.showStartupNotification = showStartupNotification
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        let prov = try c.decodeIfPresent(String.self, forKey: .provider) ?? "Gemini"
        self.provider = prov
        self.apiKey = try c.decodeIfPresent(String.self, forKey: .apiKey) ?? ""
        self.model = try c.decodeIfPresent(String.self, forKey: .model) ?? Self.defaultModel(for: prov)
        self.customEndpoint = try c.decodeIfPresent(String.self, forKey: .customEndpoint) ?? ""
        self.sendOriginalText = try c.decodeIfPresent(Bool.self, forKey: .sendOriginalText) ?? true
        self.translateExplanation = try c.decodeIfPresent(Bool.self, forKey: .translateExplanation) ?? true
        self.hideMenuBarIcon = try c.decodeIfPresent(Bool.self, forKey: .hideMenuBarIcon) ?? false
        self.showStartupNotification = try c.decodeIfPresent(Bool.self, forKey: .showStartupNotification) ?? true
    }

    var hasApiKey: Bool {
        return !apiKey.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    static func defaultModel(for provider: String) -> String {
        switch provider.lowercased() {
        case "openai": return "gpt-4o-mini"
        case "anthropic": return "claude-3-5-haiku-latest"
        case "openai-compatible": return "gpt-4o-mini"
        default: return "gemini-2.5-flash"
        }
    }

    static var settingsFileURL: URL {
        let appSupport = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        return appSupport
            .appendingPathComponent("QuickTranslateTR", isDirectory: true)
            .appendingPathComponent("settings.json")
    }

    static func load() -> LlmSettings {
        let url = settingsFileURL
        if let data = try? Data(contentsOf: url),
           let loaded = try? JSONDecoder().decode(LlmSettings.self, from: data) {
            var s = loaded
            if s.provider.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { s.provider = "Gemini" }
            if s.model.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { s.model = defaultModel(for: s.provider) }
            return s
        }

        var settings = LlmSettings()
        let env = ProcessInfo.processInfo.environment
        if let key = env["GEMINI_API_KEY"], !key.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            settings.provider = "Gemini"
            settings.apiKey = key.trimmingCharacters(in: .whitespacesAndNewlines)
            settings.model = defaultModel(for: "Gemini")
        } else if let key = env["OPENAI_API_KEY"], !key.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            settings.provider = "OpenAI"
            settings.apiKey = key.trimmingCharacters(in: .whitespacesAndNewlines)
            settings.model = defaultModel(for: "OpenAI")
        } else if let key = env["ANTHROPIC_API_KEY"], !key.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            settings.provider = "Anthropic"
            settings.apiKey = key.trimmingCharacters(in: .whitespacesAndNewlines)
            settings.model = defaultModel(for: "Anthropic")
        }
        return settings
    }

    func save() {
        let url = Self.settingsFileURL
        let dir = url.deletingLastPathComponent()
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        if let data = try? JSONEncoder().encode(self) {
            try? data.write(to: url, options: .atomic)
        }
    }
}
