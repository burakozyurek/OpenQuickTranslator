import Cocoa

// Optional CLI self-test mode: QuickTranslateTR --test "word or phrase"
let args = CommandLine.arguments
if args.count >= 3 && args[1] == "--test" {
    let input = args[2]
    let service = TranslationService()
    let sem = DispatchSemaphore(value: 0)
    service.translate(rawText: input) { res in
        print("Input: \(res.originalText)")
        print("SingleWord: \(res.isSingleWord)")
        print("Source: \(res.sourceLabel)")
        print("Lang: \(res.detectedLanguage)")
        print("Primary: \(res.primaryTranslation)")
        if res.hasEmphasizedCategory {
            print("EmphasizedCategories: \(res.emphasizedCategories.joined(separator: ", "))")
        }
        if let notice = res.notice { print("Notice: \(notice)") }
        if let err = res.errorMessage { print("Error: \(err)") }
        if let url = res.turengUrl { print("TurengUrl: \(url)") }
        for g in res.otherMeanings {
            print("[\(g.category)]")
            for e in g.entries.prefix(5) {
                print("  - \(e.meaning)" + (e.detail.isEmpty ? "" : " (\(e.detail))"))
            }
        }
        sem.signal()
    }
    sem.wait()
    exit(0)
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let delegate = AppDelegate()
app.delegate = delegate
app.run()
