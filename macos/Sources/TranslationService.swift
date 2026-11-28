import Foundation

struct MeaningEntry {
    let meaning: String
    let detail: String
}

struct MeaningGroup {
    let category: String
    let isEmphasized: Bool
    var entries: [MeaningEntry]
}

struct TranslationResult {
    var originalText: String = ""
    var primaryTranslation: String = ""
    var sourceLabel: String = ""
    var detectedLanguage: String = ""
    var isSingleWord: Bool = false
    var turengUrl: String? = nil
    var notice: String? = nil
    var errorMessage: String? = nil
    var emphasizedCategories: [String] = []
    var otherMeanings: [MeaningGroup] = []

    var hasEmphasizedCategory: Bool {
        return !emphasizedCategories.isEmpty
    }
}

final class TranslationService {
    private let session: URLSession
    private static let edgeTrimSet = CharacterSet(charactersIn: " \t\r\n.,;:!?\"'()[]{}«»“”‘’—–")

    init() {
        let config = URLSessionConfiguration.default
        config.timeoutIntervalForRequest = 10
        config.timeoutIntervalForResource = 12
        config.httpAdditionalHeaders = [
            "User-Agent": "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36",
            "Accept-Language": "en-US,en;q=0.9,tr;q=0.8"
        ]
        self.session = URLSession(configuration: config)
    }

    static func singleWordCandidate(from text: String) -> String? {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }

        let tokens = trimmed.components(separatedBy: .whitespacesAndNewlines).filter { !$0.isEmpty }
        guard tokens.count == 1 else { return nil }

        let candidate = tokens[0].trimmingCharacters(in: edgeTrimSet)
        guard !candidate.isEmpty else { return nil }

        let lower = candidate.lowercased()
        if lower.hasPrefix("http://") || lower.hasPrefix("https://") || lower.contains("://") {
            return nil
        }

        return candidate
    }

    func translate(rawText: String, completion: @escaping (TranslationResult) -> Void) {
        let trimmed = rawText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else {
            var res = TranslationResult()
            res.errorMessage = "Clipboard does not contain text."
            completion(res)
            return
        }

        if let word = Self.singleWordCandidate(from: trimmed) {
            translateSingleWord(word, completion: completion)
        } else {
            translateWithGoogle(text: trimmed, includeDictionary: false, completion: completion)
        }
    }

    func translateTextToTurkish(_ text: String, completion: @escaping (String) -> Void) {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else {
            completion("")
            return
        }
        translateWithGoogle(text: trimmed, includeDictionary: false) { res in
            if res.errorMessage == nil && !res.primaryTranslation.isEmpty {
                completion(res.primaryTranslation)
            } else {
                completion(trimmed)
            }
        }
    }

    private func translateSingleWord(_ word: String, completion: @escaping (TranslationResult) -> Void) {
        let encoded = word.lowercased().addingPercentEncoding(withAllowedCharacters: .urlPathAllowed) ?? word.lowercased()
        let turengUrl = "https://tureng.com/en/turkish-english/\(encoded)"

        fetchFromTureng(word: word, turengUrl: turengUrl) { [weak self] turengResult, wasChallenged in
            guard let self = self else { return }

            if let valid = turengResult, !valid.primaryTranslation.isEmpty {
                completion(valid)
                return
            }

            // Fall back to Google Dictionary + parallel Wiktionary category check
            let group = DispatchGroup()
            var googleResult = TranslationResult()
            var detectedCats: [String] = []

            group.enter()
            self.translateWithGoogle(text: word, includeDictionary: true) { res in
                googleResult = res
                group.leave()
            }

            group.enter()
            self.detectEmphasizedCategories(word: word) { cats in
                detectedCats = cats
                group.leave()
            }

            group.notify(queue: .global(qos: .userInitiated)) {
                googleResult.isSingleWord = true
                googleResult.turengUrl = turengUrl
                googleResult.sourceLabel = "GOOGLE DICT (TURENG FALLBACK)"
                if wasChallenged {
                    googleResult.notice = "Tureng requested browser verification; showing dictionary meanings via fallback."
                }
                if !detectedCats.isEmpty {
                    googleResult.emphasizedCategories = detectedCats
                }
                completion(googleResult)
            }
        }
    }

    private func fetchFromTureng(word: String, turengUrl: String, completion: @escaping (TranslationResult?, Bool) -> Void) {
        guard let url = URL(string: turengUrl) else {
            completion(nil, false)
            return
        }

        let task = session.dataTask(with: url) { data, response, error in
            guard error == nil, let data = data, let html = String(data: data, encoding: .utf8) else {
                completion(nil, false)
                return
            }

            let statusCode = (response as? HTTPURLResponse)?.statusCode ?? 0
            if statusCode == 403 || html.contains("_cf_chl_opt") || html.contains("Just a moment...") {
                completion(nil, true)
                return
            }

            guard (200...299).contains(statusCode) else {
                completion(nil, false)
                return
            }

            let parsed = Self.parseTurengHtml(word: word, turengUrl: turengUrl, html: html)
            completion(parsed, false)
        }
        task.resume()
    }

    private static func matchEmphasizedCategory(_ category: String) -> String? {
        let lower = category.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if lower.contains("biology") || lower.contains("biyoloji") { return "Biology" }
        if lower.contains("medical") || lower.contains("medicine") || lower.contains("tıp") { return "Medical" }
        if lower.contains("physiology") || lower.contains("fizyoloji") { return "Physiology" }
        return nil
    }

    private static func parseTurengHtml(word: String, turengUrl: String, html: String) -> TranslationResult? {
        guard let tableRegex = try? NSRegularExpression(
            pattern: #"<table[^>]*class="[^"]*searchResultsTable[^"]*"[^>]*>(.*?)</table>"#,
            options: [.dotMatchesLineSeparators, .caseInsensitive]
        ) else { return nil }

        let nsHtml = html as NSString
        guard let tableMatch = tableRegex.firstMatch(in: html, range: NSRange(location: 0, length: nsHtml.length)),
              tableMatch.numberOfRanges > 1 else {
            return nil
        }

        let tableHtml = nsHtml.substring(with: tableMatch.range(at: 1))
        guard let rowRegex = try? NSRegularExpression(pattern: #"<tr[^>]*>(.*?)</tr>"#, options: [.dotMatchesLineSeparators, .caseInsensitive]),
              let trRegex = try? NSRegularExpression(pattern: #"<td[^>]*class="[^"]*\btr\b[^"]*"[^>]*>(.*?)</td>"#, options: [.dotMatchesLineSeparators, .caseInsensitive]),
              let enRegex = try? NSRegularExpression(pattern: #"<td[^>]*class="[^"]*\ben\b[^"]*"[^>]*>(.*?)</td>"#, options: [.dotMatchesLineSeparators, .caseInsensitive]),
              let catRegex = try? NSRegularExpression(pattern: #"<td[^>]*class="[^"]*hidden-xs[^"]*"[^>]*>(.*?)</td>"#, options: [.dotMatchesLineSeparators, .caseInsensitive])
        else { return nil }

        let nsTable = tableHtml as NSString
        let rows = rowRegex.matches(in: tableHtml, range: NSRange(location: 0, length: nsTable.length))

        var groupIndices: [String: Int] = [:]
        var groups: [MeaningGroup] = []
        var seen = Set<String>()
        var primary: String? = nil
        var totalCount = 0

        for row in rows {
            let rowHtml = nsTable.substring(with: row.range(at: 1))
            let nsRow = rowHtml as NSString
            let rowRange = NSRange(location: 0, length: nsRow.length)

            guard let trMatch = trRegex.firstMatch(in: rowHtml, range: rowRange),
                  let enMatch = enRegex.firstMatch(in: rowHtml, range: rowRange) else {
                continue
            }

            let trText = cleanHtmlText(nsRow.substring(with: trMatch.range(at: 1)))
            let enText = cleanHtmlText(nsRow.substring(with: enMatch.range(at: 1)))
            guard !trText.isEmpty else { continue }

            var category = "General"
            if let catMatch = catRegex.firstMatch(in: rowHtml, range: rowRange) {
                let cat = cleanHtmlText(nsRow.substring(with: catMatch.range(at: 1)))
                if !cat.isEmpty && Int(cat) == nil {
                    category = cat
                }
            }

            if primary == nil { primary = trText }

            let dedupeKey = "\(category.lowercased())|\(trText.lowercased())"
            if seen.contains(dedupeKey) { continue }
            seen.insert(dedupeKey)

            let catKey = category.lowercased()
            let idx: Int
            if let existing = groupIndices[catKey] {
                idx = existing
            } else {
                idx = groups.count
                groupIndices[catKey] = idx
                groups.append(MeaningGroup(
                    category: category,
                    isEmphasized: matchEmphasizedCategory(category) != nil,
                    entries: []
                ))
            }

            if groups[idx].entries.count < 12 {
                let detail = enText.caseInsensitiveCompare(word) == .orderedSame ? "" : enText
                groups[idx].entries.append(MeaningEntry(meaning: trText, detail: detail))
                totalCount += 1
            }

            if totalCount >= 40 { break }
        }

        guard let primaryTranslation = primary else { return nil }

        let orderedGroups = groups.sorted { ($0.isEmphasized ? 0 : 1) < ($1.isEmphasized ? 0 : 1) }
        var emphasizedCats: [String] = []
        for g in orderedGroups where g.isEmphasized {
            if let matched = matchEmphasizedCategory(g.category), !emphasizedCats.contains(matched) {
                emphasizedCats.append(matched)
            }
        }

        return TranslationResult(
            originalText: word,
            primaryTranslation: primaryTranslation,
            sourceLabel: "TURENG",
            detectedLanguage: "EN → TR",
            isSingleWord: true,
            turengUrl: turengUrl,
            notice: nil,
            errorMessage: nil,
            emphasizedCategories: emphasizedCats,
            otherMeanings: orderedGroups
        )
    }

    private static func cleanHtmlText(_ fragment: String) -> String {
        let stripped = fragment.replacingOccurrences(of: "<[^>]+>", with: " ", options: .regularExpression)
        let decoded = stripped
            .replacingOccurrences(of: "&amp;", with: "&")
            .replacingOccurrences(of: "&quot;", with: "\"")
            .replacingOccurrences(of: "&#39;", with: "'")
            .replacingOccurrences(of: "&apos;", with: "'")
            .replacingOccurrences(of: "&lt;", with: "<")
            .replacingOccurrences(of: "&gt;", with: ">")
            .replacingOccurrences(of: "&nbsp;", with: " ")
        return decoded
            .replacingOccurrences(of: "\\s+", with: " ", options: .regularExpression)
            .trimmingCharacters(in: .whitespacesAndNewlines)
    }

    private func detectEmphasizedCategories(word: String, completion: @escaping ([String]) -> Void) {
        let clCategories = [
            "Category:en:Biology", "Category:en:Cytology", "Category:en:Genetics",
            "Category:en:Biochemistry", "Category:en:Anatomy",
            "Category:en:Medicine", "Category:en:Pathology", "Category:en:Pharmacology",
            "Category:en:Immunology", "Category:en:Surgery",
            "Category:en:Physiology", "Category:en:Neuroscience", "Category:en:Endocrinology"
        ].joined(separator: "|")

        var comps = URLComponents(string: "https://en.wiktionary.org/w/api.php")
        comps?.queryItems = [
            URLQueryItem(name: "action", value: "query"),
            URLQueryItem(name: "prop", value: "categories"),
            URLQueryItem(name: "titles", value: word.lowercased()),
            URLQueryItem(name: "clcategories", value: clCategories),
            URLQueryItem(name: "format", value: "json")
        ]

        guard let url = comps?.url else {
            completion([])
            return
        }

        var req = URLRequest(url: url, timeoutInterval: 2.5)
        req.setValue("QuickTranslateTR/1.0", forHTTPHeaderField: "User-Agent")

        let task = session.dataTask(with: req) { data, _, error in
            guard error == nil, let data = data,
                  let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let query = root["query"] as? [String: Any],
                  let pages = query["pages"] as? [String: Any] else {
                completion([])
                return
            }

            var hasBio = false, hasMed = false, hasPhys = false

            for (_, pageVal) in pages {
                guard let page = pageVal as? [String: Any],
                      let cats = page["categories"] as? [[String: Any]] else { continue }
                for cat in cats {
                    let title = (cat["title"] as? String ?? "").lowercased()
                    if title.hasSuffix(":biology") || title.hasSuffix(":cytology") ||
                       title.hasSuffix(":genetics") || title.hasSuffix(":biochemistry") ||
                       title.hasSuffix(":anatomy") {
                        hasBio = true
                    }
                    if title.hasSuffix(":medicine") || title.hasSuffix(":pathology") ||
                       title.hasSuffix(":pharmacology") || title.hasSuffix(":immunology") ||
                       title.hasSuffix(":surgery") {
                        hasMed = true
                    }
                    if title.hasSuffix(":physiology") || title.hasSuffix(":neuroscience") ||
                       title.hasSuffix(":endocrinology") {
                        hasPhys = true
                    }
                }
            }

            var matched: [String] = []
            if hasBio { matched.append("Biology") }
            if hasMed { matched.append("Medical") }
            if hasPhys { matched.append("Physiology") }
            completion(matched)
        }
        task.resume()
    }

    private func translateWithGoogle(text: String, includeDictionary: Bool, completion: @escaping (TranslationResult) -> Void) {
        let queryText = text.count > 4500 ? String(text.prefix(4500)) : text
        translateWithGoogleClient(
            originalText: text,
            queryText: queryText,
            client: "gtx",
            includeDictionary: includeDictionary
        ) { [weak self] result in
            if result.errorMessage == nil {
                completion(result)
                return
            }

            // Fallback to dict-chrome-ex client if gtx returns an unexpected/rate-limited response
            self?.translateWithGoogleClient(
                originalText: text,
                queryText: queryText,
                client: "dict-chrome-ex",
                includeDictionary: includeDictionary,
                completion: completion
            )
        }
    }

    private func translateWithGoogleClient(
        originalText: String,
        queryText: String,
        client: String,
        includeDictionary: Bool,
        completion: @escaping (TranslationResult) -> Void
    ) {
        var comps = URLComponents(string: "https://translate.googleapis.com/translate_a/single")
        var items = [
            URLQueryItem(name: "client", value: client),
            URLQueryItem(name: "sl", value: "auto"),
            URLQueryItem(name: "tl", value: "tr"),
            URLQueryItem(name: "dt", value: "t")
        ]
        if includeDictionary {
            items.append(URLQueryItem(name: "dt", value: "bd"))
        }
        comps?.queryItems = items

        guard let url = comps?.url else {
            var res = TranslationResult(originalText: originalText, sourceLabel: "GOOGLE TRANSLATE")
            res.errorMessage = "Invalid request URL."
            completion(res)
            return
        }

        // Send query text in POST form body to avoid URL length limits and query encoding issues
        var allowed = CharacterSet.alphanumerics
        allowed.insert(charactersIn: "-._~")
        let encodedQuery = queryText.addingPercentEncoding(withAllowedCharacters: allowed) ?? queryText

        var req = URLRequest(url: url)
        req.httpMethod = "POST"
        req.setValue("application/x-www-form-urlencoded; charset=UTF-8", forHTTPHeaderField: "Content-Type")
        req.httpBody = "q=\(encodedQuery)".data(using: .utf8)

        let task = session.dataTask(with: req) { data, response, error in
            if let error = error {
                var res = TranslationResult(originalText: originalText, sourceLabel: "GOOGLE TRANSLATE")
                res.errorMessage = "Translation failed: \(error.localizedDescription)"
                completion(res)
                return
            }

            let statusCode = (response as? HTTPURLResponse)?.statusCode ?? 0
            guard let rawData = data, !rawData.isEmpty else {
                var res = TranslationResult(originalText: originalText, sourceLabel: "GOOGLE TRANSLATE")
                res.errorMessage = "Empty response from Google Translate (HTTP \(statusCode))."
                completion(res)
                return
            }

            // Strip optional Google XSSI prefix if present
            var jsonData = rawData
            if let str = String(data: rawData, encoding: .utf8), str.hasPrefix(")]}'") {
                if let nl = str.firstIndex(of: "\n") {
                    let trimmedStr = String(str[str.index(after: nl)...])
                    if let d = trimmedStr.data(using: .utf8) {
                        jsonData = d
                    }
                }
            }

            guard (200...299).contains(statusCode),
                  let parsed = try? JSONSerialization.jsonObject(with: jsonData) else {
                var res = TranslationResult(originalText: originalText, sourceLabel: "GOOGLE TRANSLATE")
                res.errorMessage = "Unexpected response from Google Translate (HTTP \(statusCode))."
                completion(res)
                return
            }

            var translated = ""
            var detectedLang = "AUTO"
            var dictSections: [Any]? = nil

            if let root = parsed as? [Any] {
                if let sentences = root.first as? [Any] {
                    for item in sentences {
                        if let seg = item as? [Any], let piece = seg.first as? String {
                            translated += piece
                        } else if let str = item as? String {
                            translated += str
                        }
                    }
                }
                if root.count > 2, let lang = root[2] as? String, !lang.isEmpty {
                    detectedLang = lang.uppercased()
                }
                if includeDictionary && root.count > 1 {
                    dictSections = root[1] as? [Any]
                }
            } else if let dict = parsed as? [String: Any] {
                // dict-chrome-ex can return a dictionary object with "sentences" and "dict"
                if let sentences = dict["sentences"] as? [[String: Any]] {
                    for seg in sentences {
                        if let trans = seg["trans"] as? String {
                            translated += trans
                        }
                    }
                }
                if let src = dict["src"] as? String, !src.isEmpty {
                    detectedLang = src.uppercased()
                }
                if includeDictionary, let dictArr = dict["dict"] as? [[String: Any]] {
                    var result = TranslationResult(
                        originalText: originalText,
                        primaryTranslation: translated.trimmingCharacters(in: .whitespacesAndNewlines),
                        sourceLabel: "GOOGLE DICTIONARY",
                        detectedLanguage: "\(detectedLang) → TR",
                        isSingleWord: true
                    )
                    for sec in dictArr {
                        let rawPos = (sec["pos"] as? String ?? "Other").trimmingCharacters(in: .whitespacesAndNewlines)
                        let pos = rawPos.isEmpty ? "Other" : rawPos.prefix(1).uppercased() + rawPos.dropFirst()
                        var entries: [MeaningEntry] = []
                        if let terms = sec["terms"] as? [String] {
                            for t in terms.prefix(12) {
                                entries.append(MeaningEntry(meaning: t, detail: ""))
                            }
                        }
                        if !entries.isEmpty {
                            result.otherMeanings.append(MeaningGroup(category: pos, isEmphasized: false, entries: entries))
                        }
                    }
                    if result.primaryTranslation.isEmpty {
                        result.errorMessage = "No translation found."
                    }
                    completion(result)
                    return
                }
            } else {
                var res = TranslationResult(originalText: originalText, sourceLabel: "GOOGLE TRANSLATE")
                res.errorMessage = "Unexpected response format from Google Translate."
                completion(res)
                return
            }

            var result = TranslationResult(
                originalText: originalText,
                primaryTranslation: translated.trimmingCharacters(in: .whitespacesAndNewlines),
                sourceLabel: includeDictionary ? "GOOGLE DICTIONARY" : "GOOGLE TRANSLATE",
                detectedLanguage: "\(detectedLang) → TR",
                isSingleWord: includeDictionary
            )

            if let dictSections = dictSections {
                for secObj in dictSections {
                    guard let sec = secObj as? [Any], sec.count >= 2 else { continue }
                    let rawPos = (sec[0] as? String ?? "Other").trimmingCharacters(in: .whitespacesAndNewlines)
                    let pos = rawPos.isEmpty ? "Other" : rawPos.prefix(1).uppercased() + rawPos.dropFirst()
                    var entries: [MeaningEntry] = []

                    if sec.count > 2, let detailed = sec[2] as? [Any], !detailed.isEmpty {
                        for entryObj in detailed.prefix(12) {
                            guard let arr = entryObj as? [Any], let meaning = arr.first as? String, !meaning.isEmpty else { continue }
                            var detail = ""
                            if arr.count > 1, let backList = arr[1] as? [String] {
                                detail = backList.prefix(4).joined(separator: ", ")
                            }
                            entries.append(MeaningEntry(meaning: meaning, detail: detail))
                        }
                    } else if let simple = sec[1] as? [String] {
                        for term in simple.prefix(12) {
                            entries.append(MeaningEntry(meaning: term, detail: ""))
                        }
                    }

                    if !entries.isEmpty {
                        result.otherMeanings.append(MeaningGroup(category: pos, isEmphasized: false, entries: entries))
                    }
                }
            }

            if result.primaryTranslation.isEmpty {
                result.errorMessage = "No translation found."
            }

            completion(result)
        }
        task.resume()
    }
}
