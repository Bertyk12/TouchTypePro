namespace TouchTypePro;

public enum Finger { LPinky, LRing, LMiddle, LIndex, RIndex, RMiddle, RRing, RPinky, Thumb }
public enum Lang { En, Ru, Uk }

public static class FingerExt
{
    public static bool IsLeft(this Finger f) => (int)f <= 3;
    /// 0 pinky, 1 ring, 2 middle, 3 index, 4 thumb
    public static int Kind(this Finger f) => f switch
    {
        Finger.LPinky or Finger.RPinky => 0,
        Finger.LRing or Finger.RRing => 1,
        Finger.LMiddle or Finger.RMiddle => 2,
        Finger.LIndex or Finger.RIndex => 3,
        _ => 4,
    };
}

public static class LangExt
{
    public static string Title(this Lang l) => l.ToString().ToUpperInvariant();
    public static string FullName(this Lang l) => l switch
    {
        Lang.En => "English (QWERTY)",
        Lang.Ru => "Русский (ЙЦУКЕН)",
        _ => "Українська (ЙЦУКЕН)",
    };

    /// Letters unlocked at level 1..3 (cumulative).
    public static char[] LevelLetters(this Lang l, int level)
    {
        string l1, l2, l3;
        switch (l)
        {
            case Lang.En: l1 = "asdfjkl;"; l2 = "ghqwertyuiop"; l3 = "zxcvbnm"; break;
            case Lang.Ru: l1 = "фываолдж"; l2 = "прэйцукенгшщзхъ"; l3 = "ячсмитьбю"; break;
            default: l1 = "фіваолдж"; l2 = "прєйцукенгшщзхїґ"; l3 = "ячсмитьбю"; break;
        }
        return level switch { 1 => l1.ToCharArray(), 2 => (l1 + l2).ToCharArray(), _ => (l1 + l2 + l3).ToCharArray() };
    }
}

/// Keys are identified by their PS/2 set-1 scan code (physical position, independent of the OS layout).
public static class Sc
{
    public const int Space = 0x39, LShift = 0x2A, RShift = 0x36;

    public static readonly int[][] Rows =
    {
        new[] { 0x29, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D },
        new[] { 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B, 0x2B },
        new[] { 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28 },
        new[] { 0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32, 0x33, 0x34, 0x35 },
    };

    static readonly Finger[][] FingerRows =
    {
        new[] { Finger.LPinky, Finger.LPinky, Finger.LRing, Finger.LMiddle, Finger.LIndex, Finger.LIndex, Finger.RIndex, Finger.RIndex, Finger.RMiddle, Finger.RRing, Finger.RPinky, Finger.RPinky, Finger.RPinky },
        new[] { Finger.LPinky, Finger.LRing, Finger.LMiddle, Finger.LIndex, Finger.LIndex, Finger.RIndex, Finger.RIndex, Finger.RMiddle, Finger.RRing, Finger.RPinky, Finger.RPinky, Finger.RPinky, Finger.RPinky },
        new[] { Finger.LPinky, Finger.LRing, Finger.LMiddle, Finger.LIndex, Finger.LIndex, Finger.RIndex, Finger.RIndex, Finger.RMiddle, Finger.RRing, Finger.RPinky, Finger.RPinky },
        new[] { Finger.LPinky, Finger.LRing, Finger.LMiddle, Finger.LIndex, Finger.LIndex, Finger.RIndex, Finger.RIndex, Finger.RMiddle, Finger.RRing, Finger.RPinky },
    };

    public static Finger FingerRow(int r, int c) => FingerRows[r][c];

    public static readonly Dictionary<int, Finger> FingerOf = Build();
    static Dictionary<int, Finger> Build()
    {
        var d = new Dictionary<int, Finger> { [Space] = Finger.Thumb, [LShift] = Finger.LPinky, [RShift] = Finger.RPinky };
        for (int r = 0; r < Rows.Length; r++)
            for (int c = 0; c < Rows[r].Length; c++) d[Rows[r][c]] = FingerRows[r][c];
        return d;
    }
}

public record KeyDef(int Code, char Normal, char Shifted, Finger Finger);

public class KeyboardLayout
{
    public Lang Language;
    public KeyDef[][] Rows;
    public Dictionary<int, KeyDef> ByCode = new();
    public Dictionary<char, (int Code, bool Shift)> Reverse = new();

    public char? Character(int code, bool shift)
    {
        if (code == Sc.Space) return ' ';
        return ByCode.TryGetValue(code, out var k) ? (shift ? k.Shifted : k.Normal) : null;
    }

    public static KeyboardLayout Make(Lang lang)
    {
        string[] n, s;
        switch (lang)
        {
            case Lang.En:
                n = new[] { "`1234567890-=", "qwertyuiop[]\\", "asdfghjkl;'", "zxcvbnm,./" };
                s = new[] { "~!@#$%^&*()_+", "QWERTYUIOP{}|", "ASDFGHJKL:\"", "ZXCVBNM<>?" };
                break;
            case Lang.Ru:
                n = new[] { "ё1234567890-=", "йцукенгшщзхъ\\", "фывапролджэ", "ячсмитьбю." };
                s = new[] { "Ё!\"№;%:?*()_+", "ЙЦУКЕНГШЩЗХЪ/", "ФЫВАПРОЛДЖЭ", "ЯЧСМИТЬБЮ," };
                break;
            default:
                n = new[] { "ʼ1234567890-=", "йцукенгшщзхїґ", "фівапролджє", "ячсмитьбю." };
                s = new[] { "₴!\"№;%:?*()_+", "ЙЦУКЕНГШЩЗХЇҐ", "ФІВАПРОЛДЖЄ", "ЯЧСМИТЬБЮ," };
                break;
        }
        var L = new KeyboardLayout { Language = lang, Rows = new KeyDef[4][] };
        L.Reverse[' '] = (Sc.Space, false);
        for (int r = 0; r < 4; r++)
        {
            if (n[r].Length != Sc.Rows[r].Length || s[r].Length != n[r].Length) throw new Exception($"layout row {r} {lang}");
            L.Rows[r] = new KeyDef[n[r].Length];
            for (int i = 0; i < n[r].Length; i++)
            {
                var k = new KeyDef(Sc.Rows[r][i], n[r][i], s[r][i], Sc.FingerRow(r, i));
                L.Rows[r][i] = k;
                L.ByCode[k.Code] = k;
                if (!L.Reverse.ContainsKey(k.Normal)) L.Reverse[k.Normal] = (k.Code, false);
            }
        }
        foreach (var row in L.Rows)
            foreach (var k in row)
                if (!L.Reverse.ContainsKey(k.Shifted)) L.Reverse[k.Shifted] = (k.Code, true);
        return L;
    }

    public static readonly Dictionary<Lang, KeyboardLayout> All = new()
    {
        [Lang.En] = Make(Lang.En), [Lang.Ru] = Make(Lang.Ru), [Lang.Uk] = Make(Lang.Uk),
    };
}
