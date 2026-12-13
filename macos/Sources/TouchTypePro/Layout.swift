import Foundation

enum Finger: Int, CaseIterable {
    case lPinky, lRing, lMiddle, lIndex, rIndex, rMiddle, rRing, rPinky, thumb

    var isLeft: Bool { rawValue <= 3 }
    /// 0 pinky, 1 ring, 2 middle, 3 index, 4 thumb
    var kind: Int {
        switch self {
        case .lPinky, .rPinky: return 0
        case .lRing, .rRing: return 1
        case .lMiddle, .rMiddle: return 2
        case .lIndex, .rIndex: return 3
        case .thumb: return 4
        }
    }
}

enum KC {
    static let space: UInt16 = 49
    static let lShift: UInt16 = 56
    static let rShift: UInt16 = 60
    static let backspace: UInt16 = 51
    static let escape: UInt16 = 53
    static let tab: UInt16 = 48
    static let ret: UInt16 = 36
    static let enter: UInt16 = 76
}

enum Language: String, Codable, CaseIterable, Identifiable {
    case en, ru, uk
    var id: String { rawValue }
    var title: String { rawValue.uppercased() }
    var fullName: String {
        switch self {
        case .en: return "English (QWERTY)"
        case .ru: return "Русский (ЙЦУКЕН)"
        case .uk: return "Українська (ЙЦУКЕН)"
        }
    }

    /// Letters unlocked at level 1...3 (cumulative).
    func levelLetters(_ level: Int) -> [Character] {
        let l1: String, l2: String, l3: String
        switch self {
        case .en: l1 = "asdfjkl;"; l2 = "ghqwertyuiop"; l3 = "zxcvbnm"
        case .ru: l1 = "фываолдж"; l2 = "прэйцукенгшщзхъ"; l3 = "ячсмитьбю"
        case .uk: l1 = "фіваолдж"; l2 = "прєйцукенгшщзхїґ"; l3 = "ячсмитьбю"
        }
        switch level {
        case 1: return Array(l1)
        case 2: return Array(l1 + l2)
        default: return Array(l1 + l2 + l3)
        }
    }
}

enum PhysicalGrid {
    /// macOS virtual key codes of the four letter rows (ANSI geometry).
    static let rows: [[UInt16]] = [
        [50, 18, 19, 20, 21, 23, 22, 26, 28, 25, 29, 27, 24],
        [12, 13, 14, 15, 17, 16, 32, 34, 31, 35, 33, 30, 42],
        [0, 1, 2, 3, 5, 4, 38, 40, 37, 41, 39],
        [6, 7, 8, 9, 11, 45, 46, 43, 47, 44],
    ]
    static let fingerRows: [[Finger]] = [
        [.lPinky, .lPinky, .lRing, .lMiddle, .lIndex, .lIndex, .rIndex, .rIndex, .rMiddle, .rRing, .rPinky, .rPinky, .rPinky],
        [.lPinky, .lRing, .lMiddle, .lIndex, .lIndex, .rIndex, .rIndex, .rMiddle, .rRing, .rPinky, .rPinky, .rPinky, .rPinky],
        [.lPinky, .lRing, .lMiddle, .lIndex, .lIndex, .rIndex, .rIndex, .rMiddle, .rRing, .rPinky, .rPinky],
        [.lPinky, .lRing, .lMiddle, .lIndex, .lIndex, .rIndex, .rIndex, .rMiddle, .rRing, .rPinky],
    ]
    static let finger: [UInt16: Finger] = {
        var d: [UInt16: Finger] = [KC.space: .thumb, KC.lShift: .lPinky, KC.rShift: .rPinky]
        for (r, row) in rows.enumerated() {
            for (c, code) in row.enumerated() { d[code] = fingerRows[r][c] }
        }
        return d
    }()
}

struct KeyDef {
    let code: UInt16
    let normal: Character
    let shifted: Character
    let finger: Finger
}

struct KeyboardLayout {
    let language: Language
    let rows: [[KeyDef]]
    let byCode: [UInt16: KeyDef]
    let reverse: [Character: (code: UInt16, shift: Bool)]

    func character(code: UInt16, shift: Bool) -> Character? {
        if code == KC.space { return " " }
        guard let k = byCode[code] else { return nil }
        return shift ? k.shifted : k.normal
    }

    static func make(_ language: Language) -> KeyboardLayout {
        let n: [String], s: [String]
        switch language {
        case .en:
            n = ["`1234567890-=", "qwertyuiop[]\\", "asdfghjkl;'", "zxcvbnm,./"]
            s = ["~!@#$%^&*()_+", "QWERTYUIOP{}|", "ASDFGHJKL:\"", "ZXCVBNM<>?"]
        case .ru:
            n = ["ё1234567890-=", "йцукенгшщзхъ\\", "фывапролджэ", "ячсмитьбю."]
            s = ["Ё!\"№;%:?*()_+", "ЙЦУКЕНГШЩЗХЪ/", "ФЫВАПРОЛДЖЭ", "ЯЧСМИТЬБЮ,"]
        case .uk:
            n = ["ʼ1234567890-=", "йцукенгшщзхїґ", "фівапролджє", "ячсмитьбю."]
            s = ["₴!\"№;%:?*()_+", "ЙЦУКЕНГШЩЗХЇҐ", "ФІВАПРОЛДЖЄ", "ЯЧСМИТЬБЮ,"]
        }
        var rows: [[KeyDef]] = []
        var byCode: [UInt16: KeyDef] = [:]
        var rev: [Character: (code: UInt16, shift: Bool)] = [" ": (KC.space, false)]
        for r in 0..<4 {
            let nc = Array(n[r]), sc = Array(s[r])
            precondition(nc.count == PhysicalGrid.rows[r].count && sc.count == nc.count, "layout row \(r) \(language)")
            var row: [KeyDef] = []
            for (i, code) in PhysicalGrid.rows[r].enumerated() {
                let k = KeyDef(code: code, normal: nc[i], shifted: sc[i], finger: PhysicalGrid.fingerRows[r][i])
                row.append(k)
                byCode[code] = k
                if rev[nc[i]] == nil { rev[nc[i]] = (code, false) }
            }
            rows.append(row)
        }
        for row in rows {
            for k in row where rev[k.shifted] == nil { rev[k.shifted] = (k.code, true) }
        }
        return KeyboardLayout(language: language, rows: rows, byCode: byCode, reverse: rev)
    }

    static let all: [Language: KeyboardLayout] = {
        var d: [Language: KeyboardLayout] = [:]
        for l in Language.allCases { d[l] = make(l) }
        return d
    }()
}
