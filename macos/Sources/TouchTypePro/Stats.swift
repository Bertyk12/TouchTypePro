import Foundation

enum LangChoice: String, Codable, CaseIterable {
    case auto, en, ru, uk
}

enum RoundMode: String, Codable, CaseIterable, Identifiable {
    case t30, t60, w25, w50
    var id: String { rawValue }
    var isTime: Bool { self == .t30 || self == .t60 }
    var limit: Int {
        switch self {
        case .t30: return 30
        case .t60: return 60
        case .w25: return 25
        case .w50: return 50
        }
    }
    var title: String { isTime ? "\(limit) с" : "\(limit) слов" }
}

struct Settings: Codable, Equatable {
    var lang: LangChoice = .auto
    var level: Int = 1
    var mode: RoundMode = .t30
    var strict: Bool = false
    var punctuation: Bool = false

    init() {}
    init(from d: Decoder) throws {
        let c = try d.container(keyedBy: CodingKeys.self)
        lang = (try? c.decodeIfPresent(LangChoice.self, forKey: .lang)) ?? .auto
        level = min(4, max(1, (try? c.decodeIfPresent(Int.self, forKey: .level)) ?? 1))
        mode = (try? c.decodeIfPresent(RoundMode.self, forKey: .mode)) ?? .t30
        strict = (try? c.decodeIfPresent(Bool.self, forKey: .strict)) ?? false
        punctuation = (try? c.decodeIfPresent(Bool.self, forKey: .punctuation)) ?? false
    }
}

struct LetterStat: Codable {
    var hits = 0
    var misses = 0
    /// Exponential moving average of the inter-key delay in ms.
    var latency: Double = 0
    /// Exponential moving average of the miss rate (0...1).
    var errRate: Double = 0

    var attempts: Int { hits + misses }
}

struct SessionRecord: Codable, Identifiable {
    var id = UUID()
    var date: Date
    var language: Language
    var level: Int
    var mode: RoundMode
    var strict: Bool
    var wpm: Double
    var cpm: Double
    var accuracy: Double
    var seconds: Double
}

struct Progress: Codable {
    var settings = Settings()
    /// language code -> lower-cased key -> stat
    var letters: [String: [String: LetterStat]] = [:]
    var sessions: [SessionRecord] = []

    init() {}
    init(from d: Decoder) throws {
        let c = try d.container(keyedBy: CodingKeys.self)
        settings = (try? c.decodeIfPresent(Settings.self, forKey: .settings)) ?? Settings()
        letters = (try? c.decodeIfPresent([String: [String: LetterStat]].self, forKey: .letters)) ?? [:]
        sessions = (try? c.decodeIfPresent([SessionRecord].self, forKey: .sessions)) ?? []
    }
}

final class Store {
    let directory: URL
    var progress = Progress()
    private var fileURL: URL { directory.appendingPathComponent("progress.json") }

    init(directory: URL? = nil) {
        if let directory {
            self.directory = directory
        } else {
            let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            self.directory = base.appendingPathComponent("TouchTypePro", isDirectory: true)
        }
        try? FileManager.default.createDirectory(at: self.directory, withIntermediateDirectories: true)
        load()
    }

    private func load() {
        guard let data = try? Data(contentsOf: fileURL) else { return }
        let dec = JSONDecoder()
        dec.dateDecodingStrategy = .iso8601
        if let p = try? dec.decode(Progress.self, from: data) {
            progress = p
        } else {
            // Corrupt file: keep a backup instead of silently overwriting it.
            let bak = directory.appendingPathComponent("progress.corrupt-\(Int(Date().timeIntervalSince1970)).json")
            try? FileManager.default.moveItem(at: fileURL, to: bak)
        }
    }

    func save() {
        let enc = JSONEncoder()
        enc.dateEncodingStrategy = .iso8601
        enc.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? enc.encode(progress) else { return }
        try? data.write(to: fileURL, options: .atomic)
    }

    func reset() {
        let s = progress.settings
        progress = Progress()
        progress.settings = s
        save()
    }
}
