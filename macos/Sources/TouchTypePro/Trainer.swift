import AppKit
import Carbon.HIToolbox
import SwiftUI

enum Phase { case idle, running, finished }
enum CharState: UInt8 { case pending, correct, wrong }

struct WeakKey: Identifiable {
    var id: String { char }
    let char: String
    let latencyMs: Int
    let errorPct: Int
}

struct SessionResult {
    let wpm: Double
    let cpm: Double
    let accuracy: Double
    let seconds: Double
    let errors: Int
    let keystrokes: Int
    let weak: [WeakKey]
    let newBest: Bool
    let suggestNextLevel: Bool
}

func detectSystemLanguage() -> Language? {
    guard let src = TISCopyCurrentKeyboardInputSource()?.takeRetainedValue() else { return nil }
    if let ptr = TISGetInputSourceProperty(src, kTISPropertyInputSourceLanguages) {
        let arr = Unmanaged<CFArray>.fromOpaque(ptr).takeUnretainedValue() as? [String]
        if let first = arr?.first {
            if first.hasPrefix("ru") { return .ru }
            if first.hasPrefix("uk") { return .uk }
            if first.hasPrefix("en") { return .en }
        }
    }
    if let ptr = TISGetInputSourceProperty(src, kTISPropertyInputSourceID) {
        let id = (Unmanaged<CFString>.fromOpaque(ptr).takeUnretainedValue() as String).lowercased()
        if id.contains("russian") { return .ru }
        if id.contains("ukrainian") { return .uk }
    }
    return nil
}

final class Trainer: ObservableObject {
    static let shared = Trainer(store: Store())

    let store: Store
    @Published private(set) var settings: Settings
    @Published private(set) var language: Language = .en
    @Published private(set) var layout: KeyboardLayout = KeyboardLayout.all[.en]!

    @Published private(set) var target: [Character] = []
    @Published private(set) var states: [CharState] = []
    @Published private(set) var cursor = 0
    @Published private(set) var cursorError = false
    @Published private(set) var lines: [Range<Int>] = []

    @Published private(set) var phase: Phase = .idle
    @Published private(set) var elapsed: Double = 0
    @Published private(set) var keystrokes = 0
    @Published private(set) var errorCount = 0
    @Published private(set) var correctCount = 0
    @Published private(set) var result: SessionResult?

    @Published private(set) var flash: [UInt16: Bool] = [:]
    @Published var shiftLeft = false
    @Published var shiftRight = false
    @Published var overlayOpen = false
    @Published var confirmReset = false  // (SwiftUI @State macro is unavailable with CLT-only toolchains)
    @Published private(set) var statsRevision = 0

    private var maxChars = 44
    private var timer: Timer?
    private var startTime = 0.0
    private var lastKeyTime: Double?
    private var lastWasCorrect = false
    private var sessionKeys = Set<String>()
    private var flashToken: [UInt16: Int] = [:]
    private var recentWords: [String] = []
    private var capitalizeNext = true

    init(store: Store) {
        self.store = store
        self.settings = store.progress.settings
        resolveLanguage()
        newText()
    }

    // MARK: Settings

    func update(_ change: (inout Settings) -> Void) {
        var s = settings
        change(&s)
        s.level = min(4, max(1, s.level))
        guard s != settings else { return }
        settings = s
        store.progress.settings = s
        store.save()
        resolveLanguage()
        newText()
    }

    @discardableResult
    private func resolveLanguage() -> Bool {
        let l: Language
        switch settings.lang {
        case .auto: l = detectSystemLanguage() ?? .en
        case .en: l = .en
        case .ru: l = .ru
        case .uk: l = .uk
        }
        guard l != language || layout.language != l else { return false }
        language = l
        layout = KeyboardLayout.all[l]!
        return true
    }

    /// Called when the app becomes active: follow the macOS layout in Auto mode.
    func refreshAutoLanguage() {
        guard settings.lang == .auto, phase != .running else { return }
        if resolveLanguage() { newText() }
    }

    // MARK: Stats / weakness

    private var langStats: [String: LetterStat] { store.progress.letters[language.rawValue] ?? [:] }

    func stat(_ c: Character) -> LetterStat? { langStats[String(c).lowercased()] }

    private func latencyBaseline() -> Double {
        let v = langStats.values.filter { $0.hits >= 3 && $0.latency > 0 }.map(\.latency)
        return v.isEmpty ? 0 : v.reduce(0, +) / Double(v.count)
    }

    /// 0 = fine; larger = needs more practice. Unseen keys get a mild boost so they get introduced.
    func weakness(_ c: Character, baseline: Double? = nil) -> Double {
        guard let st = stat(c) else { return 1.2 }
        if st.attempts < 3 { return 1.0 }
        let base = baseline ?? latencyBaseline()
        var w = st.errRate * 8
        if base > 0, st.latency > 0 { w += max(0, st.latency / base - 1) * 2 }
        return min(w, 5)
    }

    private func record(_ ch: Character, hit: Bool, latency: Double?) {
        let key = String(ch).lowercased()
        var dict = store.progress.letters[language.rawValue] ?? [:]
        var st = dict[key] ?? LetterStat()
        if hit {
            st.hits += 1
            st.errRate *= 0.9
            if let l = latency { st.latency = st.latency == 0 ? l : st.latency * 0.8 + l * 0.2 }
        } else {
            st.misses += 1
            st.errRate = st.errRate * 0.9 + 0.1
        }
        dict[key] = st
        store.progress.letters[language.rawValue] = dict
        sessionKeys.insert(key)
    }

    // MARK: Text generation

    private func pick<T>(_ items: [T], _ weights: [Double]) -> T {
        let total = weights.reduce(0, +)
        var r = Double.random(in: 0..<max(total, 0.0001))
        for (i, w) in weights.enumerated() {
            r -= w
            if r < 0 { return items[i] }
        }
        return items[items.count - 1]
    }

    private func makeWords(_ count: Int) -> [String] {
        let base = latencyBaseline()
        var out: [String] = []
        if settings.level < 4 {
            let letters = language.levelLetters(settings.level)
            let w = letters.map { 1 + 3 * weakness($0, baseline: base) }
            let lens = settings.level == 1 ? 2...5 : 3...7
            for _ in 0..<count {
                let len = Int.random(in: lens)
                var s: [Character] = []
                while s.count < len {
                    let c = pick(letters, w)
                    if s.count >= 2, s[s.count - 1] == c, s[s.count - 2] == c { continue }
                    s.append(c)
                }
                out.append(String(s))
            }
            return out
        }
        let words = WordBank.words(language)
        var weights: [Double] = words.map { word in
            let uniq = Set(word)
            let sum = uniq.reduce(0.0) { $0 + weakness($1, baseline: base) }
            return min(1 + 1.5 * sum, 14)
        }
        let punct = [",", ".", "!", "?", ":"].filter { layout.reverse[Character($0)] != nil }
        for _ in 0..<count {
            for (i, w) in words.enumerated() where recentWords.contains(w) { weights[i] = 0.0001 }
            var word = pick(words, weights)
            recentWords.append(word)
            if recentWords.count > 8 { recentWords.removeFirst() }
            if settings.punctuation {
                if capitalizeNext || Double.random(in: 0..<1) < 0.08 {
                    word = word.prefix(1).uppercased() + word.dropFirst()
                }
                capitalizeNext = false
                if !punct.isEmpty, Double.random(in: 0..<1) < 0.2 {
                    let p = punct[Int.random(in: 0..<punct.count)]
                    word += p
                    if p == "." || p == "!" || p == "?" { capitalizeNext = true }
                }
            }
            out.append(word)
        }
        return out
    }

    // MARK: Session control

    func newText() {
        timer?.invalidate()
        recentWords.removeAll()
        capitalizeNext = true
        let n = settings.mode.isTime ? 90 : settings.mode.limit
        var text = makeWords(n).joined(separator: " ")
        if settings.punctuation, settings.level == 4, let last = text.last, ",:".contains(last) {
            text.removeLast()
        }
        target = Array(text)
        reset()
        relayout()
    }

    func restart() {
        timer?.invalidate()
        reset()
    }

    private func reset() {
        phase = .idle
        elapsed = 0
        cursor = 0
        states = Array(repeating: .pending, count: target.count)
        keystrokes = 0
        errorCount = 0
        correctCount = 0
        cursorError = false
        result = nil
        lastKeyTime = nil
        lastWasCorrect = false
        sessionKeys.removeAll()
        flash.removeAll()
    }

    private func extendIfNeeded() {
        guard settings.mode.isTime, target.count - cursor < 160 else { return }
        let more = " " + makeWords(50).joined(separator: " ")
        target += Array(more)
        states += Array(repeating: .pending, count: more.count)
        relayout()
    }

    func setMaxChars(_ n: Int) {
        let v = max(12, n)
        guard v != maxChars else { return }
        maxChars = v
        relayout()
    }

    private func relayout() {
        var out: [Range<Int>] = []
        let n = target.count
        var i = 0, lineStart = 0, lastBreak = -1
        while i < n {
            let ch = target[i]
            if ch != " ", i - lineStart >= maxChars {
                if lastBreak > lineStart {
                    out.append(lineStart..<lastBreak)
                    lineStart = lastBreak
                } else {
                    out.append(lineStart..<i)
                    lineStart = i
                }
                lastBreak = -1
                i = lineStart
                continue
            }
            if ch == " " { lastBreak = i + 1 }
            i += 1
        }
        if lineStart < n { out.append(lineStart..<n) }
        lines = out
    }

    func lineIndex(of cursor: Int) -> Int {
        for (i, r) in lines.enumerated() where cursor < r.upperBound { return i }
        return max(0, lines.count - 1)
    }

    // MARK: Input

    var targetKey: (code: UInt16, shift: Bool)? {
        guard phase != .finished, cursor < target.count else { return nil }
        return layout.reverse[target[cursor]]
    }

    /// Shift that should be pressed (the one opposite to the typing hand).
    var targetShiftCode: UInt16? {
        guard let k = targetKey, k.shift, let f = PhysicalGrid.finger[k.code] else { return nil }
        return f.isLeft ? KC.rShift : KC.lShift
    }

    /// Entry point from the NSEvent monitor. Returns true when the event is consumed.
    func handle(event: NSEvent) -> Bool {
        if event.type == .flagsChanged {
            switch event.keyCode {
            case KC.lShift: shiftLeft = event.modifierFlags.contains(.shift)
            case KC.rShift: shiftRight = event.modifierFlags.contains(.shift)
            default: break
            }
            return false
        }
        guard event.type == .keyDown, !overlayOpen, NSApp.keyWindow?.isSheet != true else { return false }
        if !event.modifierFlags.intersection([.command, .control]).isEmpty { return false }
        if event.isARepeat && event.keyCode != KC.backspace { return true }
        return handleKey(code: event.keyCode, shift: event.modifierFlags.contains(.shift))
    }

    @discardableResult
    func handleKey(code: UInt16, shift: Bool) -> Bool {
        switch code {
        case KC.escape: restart(); return true
        case KC.tab: newText(); return true
        case KC.ret, KC.enter:
            if phase == .finished { newText() }
            return true
        case KC.backspace:
            if phase != .finished, !settings.strict, cursor > 0 {
                cursor -= 1
                if states[cursor] == .correct { correctCount -= 1 }
                states[cursor] = .pending
                cursorError = false
            }
            return true
        default: break
        }
        guard let ch = layout.character(code: code, shift: shift) else { return false }
        guard phase != .finished, cursor < target.count else { return true }

        let now = ProcessInfo.processInfo.systemUptime
        if phase == .idle {
            phase = .running
            startTime = now
            let t = Timer(timeInterval: 0.1, repeats: true) { [weak self] _ in self?.tick() }
            RunLoop.main.add(t, forMode: .common)
            timer = t
        }
        let expected = target[cursor]
        keystrokes += 1
        if ch == expected {
            var latency: Double?
            if let last = lastKeyTime, lastWasCorrect {
                let d = (now - last) * 1000
                if d < 2500 { latency = d }
            }
            record(expected, hit: true, latency: latency)
            states[cursor] = .correct
            correctCount += 1
            cursor += 1
            cursorError = false
            lastWasCorrect = true
            flashKey(code, ok: true)
        } else {
            errorCount += 1
            record(expected, hit: false, latency: nil)
            lastWasCorrect = false
            flashKey(code, ok: false)
            if settings.strict {
                cursorError = true
            } else {
                states[cursor] = .wrong
                cursor += 1
            }
        }
        lastKeyTime = now
        extendIfNeeded()
        if cursor >= target.count { finish() }
        return true
    }

    private func flashKey(_ code: UInt16, ok: Bool) {
        flash[code] = ok
        let token = (flashToken[code] ?? 0) + 1
        flashToken[code] = token
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.22) { [weak self] in
            guard let self, self.flashToken[code] == token else { return }
            self.flash[code] = nil
        }
    }

    private func tick() {
        guard phase == .running else { return }
        elapsed = ProcessInfo.processInfo.systemUptime - startTime
        if settings.mode.isTime, elapsed >= Double(settings.mode.limit) {
            elapsed = Double(settings.mode.limit)
            finish()
        }
    }

    private func finish() {
        guard phase == .running else { return }
        timer?.invalidate()
        phase = .finished
        let dur: Double
        if settings.mode.isTime {
            dur = Double(settings.mode.limit)
            elapsed = dur
        } else {
            dur = max((lastKeyTime ?? startTime) - startTime, 0.5)
            elapsed = dur
        }
        let cpm = Double(correctCount) * 60 / dur
        let acc = keystrokes > 0 ? Double(keystrokes - errorCount) / Double(keystrokes) * 100 : 100
        let base = latencyBaseline()
        let weak: [WeakKey] = sessionKeys
            .compactMap { k -> (String, Double, LetterStat)? in
                guard let c = k.first, let st = stat(c), st.attempts >= 2 else { return nil }
                return (k, weakness(c, baseline: base), st)
            }
            .filter { $0.1 > 0.15 && $0.0 != " " }
            .sorted { $0.1 > $1.1 }
            .prefix(3)
            .map { WeakKey(char: $0.0, latencyMs: Int($0.2.latency.rounded()), errorPct: Int(($0.2.errRate * 100).rounded())) }

        let prevBest = store.progress.sessions
            .filter { $0.language == language && $0.level == settings.level && $0.mode == settings.mode }
            .map(\.wpm).max() ?? 0
        let wpm = cpm / 5
        result = SessionResult(
            wpm: wpm, cpm: cpm, accuracy: acc, seconds: dur, errors: errorCount, keystrokes: keystrokes,
            weak: Array(weak), newBest: wpm > prevBest && prevBest > 0,
            suggestNextLevel: settings.level < 4 && acc >= 95 && wpm >= 20)
        if keystrokes >= 5 {
            store.progress.sessions.append(SessionRecord(
                date: Date(), language: language, level: settings.level, mode: settings.mode,
                strict: settings.strict, wpm: wpm, cpm: cpm, accuracy: acc, seconds: dur))
            if store.progress.sessions.count > 500 { store.progress.sessions.removeFirst(store.progress.sessions.count - 500) }
        }
        store.save()
        statsRevision += 1
    }

    func resetStats() {
        store.reset()
        statsRevision += 1
        newText()
    }

    // MARK: Derived live metrics

    var liveCPM: Double { elapsed > 0.8 ? Double(correctCount) * 60 / elapsed : 0 }
    var liveWPM: Double { liveCPM / 5 }
    var liveAccuracy: Double { keystrokes > 0 ? Double(keystrokes - errorCount) / Double(keystrokes) * 100 : 100 }
    var wordsDone: Int { target.prefix(cursor).filter { $0 == " " }.count }
}
