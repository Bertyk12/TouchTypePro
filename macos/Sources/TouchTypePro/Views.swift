import AppKit
import SwiftUI

// MARK: - Colors

extension Color {
    static func dynamic(h: Double, s: Double, light: Double, dark: Double, sDark: Double? = nil) -> Color {
        Color(nsColor: NSColor(name: nil) { appearance in
            let isDark = appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
            return isDark
                ? NSColor(hue: h, saturation: sDark ?? s + 0.1, brightness: dark, alpha: 1)
                : NSColor(hue: h, saturation: s, brightness: light, alpha: 1)
        })
    }
}

enum Palette {
    static func finger(_ f: Finger) -> Color {
        let right = f.isLeft ? 0.0 : 0.035
        switch f.kind {
        case 0: return .dynamic(h: 0.80 + right, s: 0.22, light: 0.98, dark: 0.42)   // pinky: lavender
        case 1: return .dynamic(h: 0.57 + right, s: 0.24, light: 0.98, dark: 0.42)   // ring: sky
        case 2: return .dynamic(h: 0.36 + right, s: 0.24, light: 0.95, dark: 0.38)   // middle: mint
        case 3: return .dynamic(h: 0.09 + right, s: 0.28, light: 1.00, dark: 0.45)   // index: peach
        default: return .dynamic(h: 0.50, s: 0.08, light: 0.96, dark: 0.34)          // thumb
        }
    }
    static let good = Color(hue: 0.38, saturation: 0.62, brightness: 0.78)
    static let bad = Color(hue: 0.0, saturation: 0.68, brightness: 0.92)

    static func heat(_ w: Double, seen: Bool) -> Color {
        guard seen else { return Color.secondary.opacity(0.25) }
        let t = min(max(w, 0), 1.5) / 1.5
        return Color(hue: 0.36 - 0.36 * t, saturation: 0.55, brightness: 0.85)
    }
}

// MARK: - Root

struct ContentView: View {
    @ObservedObject var t: Trainer

    var body: some View {
        VStack(spacing: 16) {
            ControlsBar(t: t)
            LettersRow(t: t)
            MetricsRow(t: t)
            ZStack {
                if let r = t.result {
                    ResultCard(t: t, r: r).transition(.opacity)
                } else {
                    TypingView(t: t).transition(.opacity)
                }
            }
            .frame(height: 190)
            .animation(.easeInOut(duration: 0.18), value: t.phase)
            Text("Tab — новый текст   ·   Esc — заново   ·   Backspace — исправить")
                .font(.caption)
                .foregroundStyle(.tertiary)
            Spacer(minLength: 0)
            KeyboardView(t: t)
        }
        .padding(.horizontal, 32)
        .padding(.top, 20)
        .padding(.bottom, 24)
        .frame(minWidth: 840, minHeight: 740)
        .background(Color(nsColor: .windowBackgroundColor))
        .sheet(isPresented: $t.overlayOpen) { StatsView(t: t) }
    }
}

// MARK: - Controls

struct ControlsBar: View {
    @ObservedObject var t: Trainer

    var body: some View {
        HStack(spacing: 14) {
            Picker("", selection: Binding(get: { t.settings.lang }, set: { v in t.update { $0.lang = v } })) {
                Text("Auto").tag(LangChoice.auto)
                Text("EN").tag(LangChoice.en)
                Text("RU").tag(LangChoice.ru)
                Text("UK").tag(LangChoice.uk)
            }
            .pickerStyle(.segmented).labelsHidden().frame(width: 190)
            .help("Язык / раскладка. Auto — по текущей раскладке macOS")

            Picker("", selection: Binding(get: { t.settings.level }, set: { v in t.update { $0.level = v } })) {
                ForEach(1...4, id: \.self) { Text("\($0)").tag($0) }
            }
            .pickerStyle(.segmented).labelsHidden().frame(width: 130)
            .help("Уровень: 1 — домашний ряд, 2 — + верхний ряд, 3 — все буквы, 4 — слова")

            Picker("", selection: Binding(get: { t.settings.mode }, set: { v in t.update { $0.mode = v } })) {
                ForEach(RoundMode.allCases) { Text($0.title).tag($0) }
            }
            .pickerStyle(.menu).labelsHidden().frame(width: 100)

            Toggle("Строгий", isOn: Binding(get: { t.settings.strict }, set: { v in t.update { $0.strict = v } }))
                .toggleStyle(.switch).controlSize(.small)
                .help("Курсор не идёт дальше, пока не нажата верная клавиша")

            Toggle("Aa ,.", isOn: Binding(get: { t.settings.punctuation }, set: { v in t.update { $0.punctuation = v } }))
                .toggleStyle(.switch).controlSize(.small)
                .disabled(t.settings.level < 4)
                .help("Заглавные буквы и пунктуация (уровень 4)")

            Spacer()
            Button { t.overlayOpen = true } label: { Label("Статистика", systemImage: "chart.bar") }
                .controlSize(.small)
        }
        .controlSize(.small)
    }
}

struct LettersRow: View {
    @ObservedObject var t: Trainer

    var body: some View {
        let _ = t.statsRevision
        HStack(spacing: 5) {
            Text(levelTitle).font(.caption).foregroundStyle(.secondary).padding(.trailing, 6)
            if t.settings.level < 4 {
                ForEach(Array(t.language.levelLetters(t.settings.level).enumerated()), id: \.offset) { _, c in
                    let st = t.stat(c)
                    Text(String(c).uppercased())
                        .font(.system(size: 12, weight: .semibold, design: .monospaced))
                        .frame(width: 22, height: 22)
                        .background(RoundedRectangle(cornerRadius: 5).fill(Palette.heat(t.weakness(c), seen: (st?.attempts ?? 0) >= 3).opacity(0.35)))
                }
            } else {
                Text("\(WordBank.words(t.language).count) частых слов").font(.caption).foregroundStyle(.tertiary)
            }
            Spacer()
        }
        .frame(height: 24)
    }

    var levelTitle: String {
        switch t.settings.level {
        case 1: return "Уровень 1 · домашний ряд"
        case 2: return "Уровень 2 · + верхний ряд"
        case 3: return "Уровень 3 · все буквы"
        default: return "Уровень 4 · слова" + (t.settings.punctuation ? " · Aa ,." : "")
        }
    }
}

// MARK: - Metrics

struct MetricsRow: View {
    @ObservedObject var t: Trainer

    var body: some View {
        HStack(spacing: 0) {
            metric(String(Int(t.liveCPM.rounded())), "зн/мин")
            metric(String(Int(t.liveWPM.rounded())), "слов/мин")
            metric(String(format: "%.0f%%", t.liveAccuracy), "точность")
            metric(progress, t.settings.mode.isTime ? "осталось" : "слов")
        }
    }

    var progress: String {
        if t.settings.mode.isTime {
            return String(max(0, Int(ceil(Double(t.settings.mode.limit) - t.elapsed))))
        }
        return "\(t.wordsDone)/\(t.settings.mode.limit)"
    }

    func metric(_ value: String, _ label: String) -> some View {
        VStack(spacing: 2) {
            Text(value).font(.system(size: 34, weight: .light, design: .rounded)).monospacedDigit()
            Text(label).font(.caption).foregroundStyle(.secondary)
        }
        .frame(maxWidth: .infinity)
    }
}

// MARK: - Typing area

enum TypeFont {
    static let size: CGFloat = 30
    static let font = NSFont(name: "Menlo", size: size) ?? NSFont.monospacedSystemFont(ofSize: size, weight: .regular)
    static let charWidth: CGFloat = ("W" as NSString).size(withAttributes: [.font: font]).width
    static let lineHeight: CGFloat = 46
}

struct TypingView: View {
    @ObservedObject var t: Trainer

    var body: some View {
        GeometryReader { geo in
            let cur = t.lineIndex(of: t.cursor)
            let first = max(0, cur - 1)
            let visible = Array(t.lines.indices.dropFirst(first).prefix(3))
            VStack(alignment: .leading, spacing: 0) {
                ForEach(visible, id: \.self) { i in
                    Text(attributed(t.lines[i]))
                        .lineLimit(1)
                        .fixedSize()
                        .frame(height: TypeFont.lineHeight, alignment: .leading)
                        .transition(.opacity)
                }
            }
            .frame(maxWidth: .infinity, alignment: .topLeading)
            .animation(.easeOut(duration: 0.12), value: first)
            .onAppear { t.setMaxChars(chars(geo.size.width)) }
            .onChange(of: geo.size.width) { _, w in t.setMaxChars(chars(w)) }
        }
    }

    func chars(_ w: CGFloat) -> Int { Int(w / TypeFont.charWidth) - 2 }

    func attributed(_ range: Range<Int>) -> AttributedString {
        var out = AttributedString()
        for i in range {
            var piece = AttributedString(String(t.target[i]))
            piece.font = Font(TypeFont.font as CTFont)
            switch t.states[i] {
            case .pending: piece.foregroundColor = Color.primary.opacity(0.32)
            case .correct: piece.foregroundColor = Color.primary
            case .wrong:
                piece.foregroundColor = Palette.bad
                if t.target[i] == " " { piece.backgroundColor = Palette.bad.opacity(0.3) }
            }
            if i == t.cursor, t.phase != .finished {
                piece.backgroundColor = (t.cursorError ? Palette.bad : Color.accentColor).opacity(0.28)
                piece.underlineStyle = .single
                if t.cursorError { piece.foregroundColor = Palette.bad }
            }
            out += piece
        }
        return out
    }
}

// MARK: - Result

struct ResultCard: View {
    @ObservedObject var t: Trainer
    let r: SessionResult

    var body: some View {
        HStack(alignment: .top, spacing: 36) {
            VStack(alignment: .leading, spacing: 6) {
                HStack(alignment: .firstTextBaseline, spacing: 6) {
                    Text(String(Int(r.wpm.rounded()))).font(.system(size: 64, weight: .light, design: .rounded))
                    Text("слов/мин").foregroundStyle(.secondary)
                }
                Text(String(format: "%.0f зн/мин  ·  %.1f%% точность  ·  %d ошибок  ·  %.0f с",
                            r.cpm, r.accuracy, r.errors, r.seconds))
                    .font(.callout).foregroundStyle(.secondary).monospacedDigit()
                if r.newBest { Text("Новый рекорд").font(.callout.weight(.semibold)).foregroundStyle(Palette.good) }
                if r.suggestNextLevel {
                    Button("Точность отличная — перейти на уровень \(t.settings.level + 1)") {
                        t.update { $0.level += 1 }
                    }.controlSize(.small)
                }
                Spacer(minLength: 0)
                HStack {
                    Button("Дальше  ⇥") { t.newText() }.keyboardShortcut(.defaultAction)
                    Button("Повторить  ⎋") { t.restart() }
                }.controlSize(.small)
            }
            VStack(alignment: .leading, spacing: 8) {
                Text("Слабые клавиши").font(.caption).foregroundStyle(.secondary)
                if r.weak.isEmpty {
                    Text("Явных слабых мест нет").foregroundStyle(.tertiary)
                } else {
                    ForEach(r.weak) { w in
                        HStack(spacing: 10) {
                            Text(w.char.uppercased())
                                .font(.system(size: 22, weight: .semibold, design: .monospaced))
                                .frame(width: 40, height: 36)
                                .background(RoundedRectangle(cornerRadius: 8).fill(Palette.bad.opacity(0.18)))
                            Text("\(w.latencyMs) мс · ошибки \(w.errorPct)%")
                                .font(.callout).foregroundStyle(.secondary).monospacedDigit()
                        }
                    }
                }
                Spacer(minLength: 0)
            }
            Spacer(minLength: 0)
        }
        .padding(20)
        .background(RoundedRectangle(cornerRadius: 14).fill(Color.primary.opacity(0.04)))
    }
}

// MARK: - On-screen keyboard

struct KeyboardView: View {
    @ObservedObject var t: Trainer
    let u: CGFloat = 50

    var body: some View {
        let tk = t.targetKey
        let tShift = t.targetShiftCode
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                ForEach(t.layout.rows[0], id: \.code) { k in letterKey(k, w: 1, target: tk) }
                plain("⌫", w: 2)
            }
            HStack(spacing: 0) {
                plain("⇥", w: 1.5)
                ForEach(Array(t.layout.rows[1].enumerated()), id: \.element.code) { i, k in
                    letterKey(k, w: i == 12 ? 1.5 : 1, target: tk)
                }
            }
            HStack(spacing: 0) {
                plain("⇪", w: 1.75)
                ForEach(t.layout.rows[2], id: \.code) { k in letterKey(k, w: 1, target: tk) }
                plain("⏎", w: 2.25)
            }
            HStack(spacing: 0) {
                shiftKey(KC.lShift, w: 2.25, target: tShift)
                ForEach(t.layout.rows[3], id: \.code) { k in letterKey(k, w: 1, target: tk) }
                shiftKey(KC.rShift, w: 2.75, target: tShift)
            }
            HStack(spacing: 0) {
                Spacer().frame(width: u * 4.375)
                cap(w: 6.25, top: nil, main: "", finger: .thumb, isTarget: tk?.code == KC.space,
                    flash: t.flash[KC.space], pressed: false, bump: false)
                Spacer()
            }
        }
        .frame(width: u * 15, height: u * 5)
    }

    func letterKey(_ k: KeyDef, w: CGFloat, target: (code: UInt16, shift: Bool)?) -> some View {
        let isLetter = k.normal.isLetter
        return cap(w: w, top: isLetter ? nil : String(k.shifted), main: isLetter ? String(k.normal).uppercased() : String(k.normal),
                   finger: k.finger, isTarget: target?.code == k.code, flash: t.flash[k.code], pressed: false,
                   bump: k.code == 3 || k.code == 38)
    }

    func shiftKey(_ code: UInt16, w: CGFloat, target: UInt16?) -> some View {
        let down = code == KC.lShift ? t.shiftLeft : t.shiftRight
        return cap(w: w, top: nil, main: "⇧", finger: PhysicalGrid.finger[code]!, isTarget: target == code,
                   flash: nil, pressed: down, bump: false)
    }

    func plain(_ label: String, w: CGFloat) -> some View {
        RoundedRectangle(cornerRadius: 8)
            .fill(Color.primary.opacity(0.04))
            .overlay(Text(label).font(.system(size: 14)).foregroundStyle(.tertiary))
            .frame(width: w * u - 6, height: u - 6)
            .padding(3)
    }

    func cap(w: CGFloat, top: String?, main: String, finger: Finger, isTarget: Bool,
             flash: Bool?, pressed: Bool, bump: Bool) -> some View {
        let shape = RoundedRectangle(cornerRadius: 8)
        return ZStack {
            shape.fill(Palette.finger(finger))
            if let f = flash { shape.fill((f ? Palette.good : Palette.bad).opacity(0.9)) }
            if pressed { shape.fill(Color.accentColor.opacity(0.35)) }
            shape.strokeBorder(isTarget ? Color.accentColor : Color.primary.opacity(0.10), lineWidth: isTarget ? 2.5 : 0.5)
            VStack(spacing: 0) {
                if let top { Text(top).font(.system(size: 10)).foregroundStyle(.secondary) }
                Text(main).font(.system(size: 16, weight: .medium, design: .rounded)).foregroundStyle(Color.primary.opacity(0.85))
            }
            if bump {
                Capsule().fill(Color.primary.opacity(0.35)).frame(width: 14, height: 2.5).offset(y: u / 2 - 11)
            }
        }
        .frame(width: w * u - 6, height: u - 6)
        .scaleEffect(isTarget ? 1.06 : 1)
        .shadow(color: isTarget ? Color.accentColor.opacity(0.5) : .clear, radius: 6)
        .padding(3)
        .zIndex(isTarget ? 1 : 0)
        .animation(.easeOut(duration: 0.15), value: flash)
        .animation(.easeOut(duration: 0.12), value: isTarget)
        .animation(.easeOut(duration: 0.1), value: pressed)
    }
}

// MARK: - Stats sheet

struct StatsView: View {
    @ObservedObject var t: Trainer

    var body: some View {
        let _ = t.statsRevision
        VStack(alignment: .leading, spacing: 16) {
            HStack {
                Text("Статистика · \(t.language.fullName)").font(.headline)
                Spacer()
                Button("Закрыть") { t.overlayOpen = false }.keyboardShortcut(.cancelAction)
            }
            Text("Клавиши").font(.subheadline).foregroundStyle(.secondary)
            VStack(spacing: 4) {
                ForEach(0..<4, id: \.self) { r in
                    HStack(spacing: 4) {
                        ForEach(t.layout.rows[r], id: \.code) { k in
                            if k.normal.isLetter || r == 2 || r == 3 { cell(k.normal) }
                        }
                    }
                }
            }
            Text("Последние сессии").font(.subheadline).foregroundStyle(.secondary)
            let recent = Array(t.store.progress.sessions.suffix(12).reversed())
            if recent.isEmpty {
                Text("Пока нет сессий").foregroundStyle(.tertiary)
            } else {
                ScrollView {
                    VStack(spacing: 4) {
                        ForEach(recent) { s in
                            HStack {
                                Text(s.date.formatted(date: .abbreviated, time: .shortened)).frame(width: 150, alignment: .leading)
                                Text("\(s.language.title) · ур.\(s.level) · \(s.mode.title)").frame(width: 170, alignment: .leading)
                                Text(String(format: "%.0f WPM", s.wpm)).frame(width: 80, alignment: .trailing)
                                Text(String(format: "%.1f%%", s.accuracy)).frame(width: 70, alignment: .trailing)
                                if s.strict { Text("строгий").foregroundStyle(.secondary) }
                                Spacer()
                            }
                            .font(.callout).monospacedDigit()
                        }
                    }
                }.frame(maxHeight: 200)
            }
            HStack {
                Text("Данные: ~/Library/Application Support/TouchTypePro/progress.json")
                    .font(.caption).foregroundStyle(.tertiary)
                Spacer()
                Button("Сбросить статистику…", role: .destructive) { t.confirmReset = true }.controlSize(.small)
            }
        }
        .padding(24)
        .frame(width: 720)
        .confirmationDialog("Удалить всю статистику по буквам и историю сессий?", isPresented: $t.confirmReset) {
            Button("Удалить", role: .destructive) { t.resetStats() }
            Button("Отмена", role: .cancel) {}
        }
    }

    func cell(_ c: Character) -> some View {
        let st = t.stat(c)
        let seen = (st?.attempts ?? 0) >= 3
        let tip = st.map { "\($0.hits) верно, \($0.misses) ошибок, \(Int($0.latency)) мс" } ?? "нет данных"
        return Text(String(c).uppercased())
            .font(.system(size: 13, weight: .semibold, design: .monospaced))
            .frame(width: 40, height: 32)
            .background(RoundedRectangle(cornerRadius: 6).fill(Palette.heat(t.weakness(c), seen: seen).opacity(0.45)))
            .help(tip)
    }
}

// MARK: - App

final class AppDelegate: NSObject, NSApplicationDelegate {
    var monitor: Any?

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.regular)
        NSApp.activate(ignoringOtherApps: true)
        monitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .flagsChanged]) { event in
            Trainer.shared.handle(event: event) ? nil : event
        }
        NotificationCenter.default.addObserver(forName: NSApplication.didBecomeActiveNotification, object: nil, queue: .main) { _ in
            Trainer.shared.refreshAutoLanguage()
        }
        NotificationCenter.default.addObserver(forName: NSApplication.didResignActiveNotification, object: nil, queue: .main) { _ in
            Trainer.shared.shiftLeft = false
            Trainer.shared.shiftRight = false
        }
    }

    func applicationWillTerminate(_ notification: Notification) { Trainer.shared.store.save() }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }
}

@main
struct TouchTypeProApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var delegate

    init() {
        if CommandLine.arguments.contains("--selftest") { exit(SelfTest.run()) }
    }

    var body: some Scene {
        WindowGroup("TouchTypePro") {
            ContentView(t: Trainer.shared)
        }
        .defaultSize(width: 920, height: 800)
        .commands { CommandGroup(replacing: .newItem) {} }
    }
}
