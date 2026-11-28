import Foundation

final class LlmService {
    private let session: URLSession

    init() {
        let config = URLSessionConfiguration.default
        config.timeoutIntervalForRequest = 30
        config.timeoutIntervalForResource = 35
        self.session = URLSession(configuration: config)
    }

    func explain(
        translation: TranslationResult,
        settings: LlmSettings,
        completion: @escaping (Result<String, Error>) -> Void
    ) {
        guard settings.hasApiKey else {
            completion(.failure(NSError(domain: "LlmService", code: 1, userInfo: [NSLocalizedDescriptionKey: "No LLM API key is configured."])))
            return
        }

        let prompt = Self.buildPrompt(translation: translation, settings: settings)
        let provider = settings.provider.trimmingCharacters(in: .whitespacesAndNewlines)
        let model = settings.model.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
            ? LlmSettings.defaultModel(for: provider)
            : settings.model.trimmingCharacters(in: .whitespacesAndNewlines)
        let apiKey = settings.apiKey.trimmingCharacters(in: .whitespacesAndNewlines)

        switch provider.lowercased() {
        case "gemini":
            callGemini(apiKey: apiKey, model: model, prompt: prompt, completion: completion)
        case "anthropic":
            callAnthropic(apiKey: apiKey, model: model, prompt: prompt, completion: completion)
        default:
            let endpoint: String
            if provider.lowercased() == "openai-compatible" && !settings.customEndpoint.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                endpoint = settings.customEndpoint.trimmingCharacters(in: .whitespacesAndNewlines)
            } else {
                endpoint = "https://api.openai.com/v1/chat/completions"
            }
            callOpenAiCompatible(endpoint: endpoint, apiKey: apiKey, model: model, prompt: prompt, completion: completion)
        }
    }

    private static func buildPrompt(translation: TranslationResult, settings: LlmSettings) -> String {
        let inputText = settings.sendOriginalText
            ? translation.originalText
            : (translation.primaryTranslation.isEmpty ? translation.originalText : translation.primaryTranslation)

        var lines: [String] = []
        if translation.isSingleWord {
            lines.append("Explain the following word clearly and concisely in plain text (no markdown asterisks or headings).")
            lines.append("Word: \(inputText)")
            if translation.hasEmphasizedCategory {
                lines.append("Categories: \(translation.emphasizedCategories.joined(separator: ", "))")
                lines.append("Emphasize its Biology / Medical / Physiology meaning and context.")
            }
            lines.append("Include: 1) Core meaning and nuance, 2) Key context or common usage, 3) One short example sentence. Keep it under 120 words.")
        } else {
            lines.append("Explain the following sentence/phrase clearly and concisely in plain text (no markdown asterisks or headings).")
            lines.append("Text: \(inputText)")
            lines.append("Explain the overall meaning, any idioms, technical terms, or grammar nuances. Keep it under 140 words.")
        }
        return lines.joined(separator: "\n")
    }

    private func callGemini(apiKey: String, model: String, prompt: String, completion: @escaping (Result<String, Error>) -> Void) {
        let encodedModel = model.addingPercentEncoding(withAllowedCharacters: .urlPathAllowed) ?? model
        let encodedKey = apiKey.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? apiKey
        guard let url = URL(string: "https://generativelanguage.googleapis.com/v1beta/models/\(encodedModel):generateContent?key=\(encodedKey)") else {
            completion(.failure(makeError("Invalid Gemini URL.")))
            return
        }

        let payload: [String: Any] = [
            "contents": [
                ["parts": [["text": prompt]]]
            ]
        ]

        postJson(url: url, headers: [:], payload: payload) { result in
            switch result {
            case .failure(let err):
                completion(.failure(err))
            case .success(let (status, data)):
                guard (200...299).contains(status) else {
                    completion(.failure(self.makeError("Gemini API error (\(status)): \(self.extractError(data))")))
                    return
                }
                if let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                   let candidates = root["candidates"] as? [[String: Any]],
                   let first = candidates.first,
                   let content = first["content"] as? [String: Any],
                   let parts = content["parts"] as? [[String: Any]] {
                    let text = parts.compactMap { $0["text"] as? String }.joined().trimmingCharacters(in: .whitespacesAndNewlines)
                    if !text.isEmpty {
                        completion(.success(text))
                        return
                    }
                }
                completion(.failure(self.makeError("Empty response from Gemini API.")))
            }
        }
    }

    private func callOpenAiCompatible(endpoint: String, apiKey: String, model: String, prompt: String, completion: @escaping (Result<String, Error>) -> Void) {
        guard let url = URL(string: endpoint) else {
            completion(.failure(makeError("Invalid LLM endpoint URL.")))
            return
        }

        let payload: [String: Any] = [
            "model": model,
            "temperature": 0.3,
            "messages": [
                ["role": "system", "content": "You are a helpful, concise dictionary and language tutor who explains words and sentences clearly."],
                ["role": "user", "content": prompt]
            ]
        ]

        postJson(url: url, headers: ["Authorization": "Bearer \(apiKey)"], payload: payload) { result in
            switch result {
            case .failure(let err):
                completion(.failure(err))
            case .success(let (status, data)):
                guard (200...299).contains(status) else {
                    completion(.failure(self.makeError("LLM API error (\(status)): \(self.extractError(data))")))
                    return
                }
                if let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                   let choices = root["choices"] as? [[String: Any]],
                   let first = choices.first,
                   let message = first["message"] as? [String: Any],
                   let content = message["content"] as? String {
                    let text = content.trimmingCharacters(in: .whitespacesAndNewlines)
                    if !text.isEmpty {
                        completion(.success(text))
                        return
                    }
                }
                completion(.failure(self.makeError("Empty response from LLM API.")))
            }
        }
    }

    private func callAnthropic(apiKey: String, model: String, prompt: String, completion: @escaping (Result<String, Error>) -> Void) {
        guard let url = URL(string: "https://api.anthropic.com/v1/messages") else {
            completion(.failure(makeError("Invalid Anthropic URL.")))
            return
        }

        let payload: [String: Any] = [
            "model": model,
            "max_tokens": 400,
            "messages": [
                ["role": "user", "content": prompt]
            ]
        ]

        let headers = [
            "x-api-key": apiKey,
            "anthropic-version": "2023-06-01"
        ]

        postJson(url: url, headers: headers, payload: payload) { result in
            switch result {
            case .failure(let err):
                completion(.failure(err))
            case .success(let (status, data)):
                guard (200...299).contains(status) else {
                    completion(.failure(self.makeError("Anthropic API error (\(status)): \(self.extractError(data))")))
                    return
                }
                if let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                   let blocks = root["content"] as? [[String: Any]] {
                    let text = blocks.compactMap { $0["text"] as? String }.joined().trimmingCharacters(in: .whitespacesAndNewlines)
                    if !text.isEmpty {
                        completion(.success(text))
                        return
                    }
                }
                completion(.failure(self.makeError("Empty response from Anthropic API.")))
            }
        }
    }

    private func postJson(url: URL, headers: [String: String], payload: [String: Any], completion: @escaping (Result<(Int, Data), Error>) -> Void) {
        var req = URLRequest(url: url)
        req.httpMethod = "POST"
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        for (k, v) in headers {
            req.setValue(v, forHTTPHeaderField: k)
        }
        req.httpBody = try? JSONSerialization.data(withJSONObject: payload)

        session.dataTask(with: req) { data, response, error in
            if let error = error {
                completion(.failure(error))
                return
            }
            let status = (response as? HTTPURLResponse)?.statusCode ?? 0
            completion(.success((status, data ?? Data())))
        }.resume()
    }

    private func extractError(_ data: Data) -> String {
        if let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
            if let errObj = root["error"] as? [String: Any], let msg = errObj["message"] as? String {
                return msg
            }
            if let msg = root["error"] as? String {
                return msg
            }
        }
        let raw = String(data: data, encoding: .utf8) ?? "Unknown error"
        return raw.count > 180 ? String(raw.prefix(180)) + "..." : raw
    }

    private func makeError(_ message: String) -> NSError {
        return NSError(domain: "LlmService", code: 1, userInfo: [NSLocalizedDescriptionKey: message])
    }
}
