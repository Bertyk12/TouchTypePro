using System.Diagnostics;
using System.Windows.Threading;

namespace TouchTypePro;

public enum Phase { Idle, Running, Finished }
public enum CharState : byte { Pending, Correct, Wrong }

public record WeakKey(string Char, int LatencyMs, int ErrorPct);
public record SessionResult(double Wpm, double Cpm, double Accuracy, double Seconds, int Errors, int Keystrokes,
                            List<WeakKey> Weak, bool NewBest, bool SuggestNextLevel);

public class Trainer
{
    public readonly Store Store;
    public Settings S => Store.Progress.Settings;
    public Lang Language = Lang.En;
    public KeyboardLayout Layout = KeyboardLayout.All[Lang.En];

    public List<char> Target = new();
    public List<CharState> States = new();
    public int Cursor;
    public bool CursorError;
    public List<(int Start, int End)> Lines = new();

    public Phase Phase = Phase.Idle;
    public double Elapsed;
    public int Keystrokes, ErrorCount, CorrectCount;
    public SessionResult Result;

    public Dictionary<int, bool> Flash = new();
    public bool ShiftLeft, ShiftRight;
    public int StatsRevision;

    /// Raised whenever visible state changes.
    public event Action Changed;

    int maxChars = 44;
    DispatcherTimer timer;
    double startTime;
    double? lastKeyTime;
    bool lastWasCorrect;
    readonly HashSet<string> sessionKeys = new();
    readonly Dictionary<int, int> flashToken = new();
    readonly List<string> recentWords = new();
    bool capitalizeNext = true;
    readonly Random rng = new();

    static double Now() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    void Notify() => Changed?.Invoke();

    public Trainer(Store store, Func<Lang?> detect = null)
    {
        Store = store;
        this.detect = detect ?? (() => null);
        ResolveLanguage();
        NewText();
    }
    readonly Func<Lang?> detect;

    // ---- Settings ----

    public void Update(Func<Settings, Settings> change)
    {
        var s = change(S);
        s = s with { Level = Math.Min(4, Math.Max(1, s.Level)) };
        if (s == S) return;
        Store.Progress.Settings = s;
        Store.Save();
        ResolveLanguage();
        NewText();
    }

    bool ResolveLanguage()
    {
        var l = S.Lang switch
        {
            LangChoice.Auto => detect() ?? Lang.En,
            LangChoice.En => Lang.En,
            LangChoice.Ru => Lang.Ru,
            _ => Lang.Uk,
        };
        if (l == Language && Layout.Language == l) return false;
        Language = l;
        Layout = KeyboardLayout.All[l];
        return true;
    }

    /// Called when the window is activated: follow the OS layout in Auto mode.
    public void RefreshAutoLanguage()
    {
        if (S.Lang != LangChoice.Auto || Phase == Phase.Running) return;
        if (ResolveLanguage()) NewText();
    }

    // ---- Stats / weakness ----

    Dictionary<string, LetterStat> LangStats =>
        Store.Progress.Letters.TryGetValue(Language.ToString().ToLowerInvariant(), out var d) ? d : new();

    public LetterStat Stat(char c) =>
        LangStats.TryGetValue(c.ToString().ToLowerInvariant(), out var st) ? st : null;

    double LatencyBaseline()
    {
        var v = LangStats.Values.Where(x => x.Hits >= 3 && x.Latency > 0).Select(x => x.Latency).ToList();
        return v.Count == 0 ? 0 : v.Average();
    }

    /// 0 = fine; larger = needs more practice. Unseen keys get a mild boost so they get introduced.
    public double Weakness(char c, double? baseline = null)
    {
        var st = Stat(c);
        if (st == null) return 1.2;
        if (st.Attempts < 3) return 1.0;
        var b = baseline ?? LatencyBaseline();
        double w = st.ErrRate * 8;
        if (b > 0 && st.Latency > 0) w += Math.Max(0, st.Latency / b - 1) * 2;
        return Math.Min(w, 5);
    }

    void Record(char ch, bool hit, double? latency)
    {
        var lang = Language.ToString().ToLowerInvariant();
        var key = ch.ToString().ToLowerInvariant();
        if (!Store.Progress.Letters.TryGetValue(lang, out var dict))
            Store.Progress.Letters[lang] = dict = new();
        if (!dict.TryGetValue(key, out var st)) dict[key] = st = new LetterStat();
        if (hit)
        {
            st.Hits++;
            st.ErrRate *= 0.9;
            if (latency is double l) st.Latency = st.Latency == 0 ? l : st.Latency * 0.8 + l * 0.2;
        }
        else
        {
            st.Misses++;
            st.ErrRate = st.ErrRate * 0.9 + 0.1;
        }
        sessionKeys.Add(key);
    }

    // ---- Text generation ----

    T Pick<T>(IList<T> items, IList<double> weights)
    {
        double total = weights.Sum();
        double r = rng.NextDouble() * Math.Max(total, 0.0001);
        for (int i = 0; i < weights.Count; i++)
        {
            r -= weights[i];
            if (r < 0) return items[i];
        }
        return items[items.Count - 1];
    }

    List<string> MakeWords(int count)
    {
        double bl = LatencyBaseline();
        var outList = new List<string>();
        if (S.Level < 4)
        {
            var letters = Language.LevelLetters(S.Level);
            var w = letters.Select(c => 1 + 3 * Weakness(c, bl)).ToList();
            for (int n = 0; n < count; n++)
            {
                int len = S.Level == 1 ? rng.Next(2, 6) : rng.Next(3, 8);
                var s = new List<char>();
                while (s.Count < len)
                {
                    char c = Pick(letters, w);
                    if (s.Count >= 2 && s[^1] == c && s[^2] == c) continue;
                    s.Add(c);
                }
                outList.Add(new string(s.ToArray()));
            }
            return outList;
        }
        var words = WordBank.Words(Language);
        var weights = words.Select(word =>
        {
            double sum = word.Distinct().Sum(c => Weakness(c, bl));
            return Math.Min(1 + 1.5 * sum, 14);
        }).ToList();
        var punct = new[] { ",", ".", "!", "?", ":" }.Where(p => Layout.Reverse.ContainsKey(p[0])).ToArray();
        for (int n = 0; n < count; n++)
        {
            for (int i = 0; i < words.Length; i++) if (recentWords.Contains(words[i])) weights[i] = 0.0001;
            var word = Pick(words, weights);
            recentWords.Add(word);
            if (recentWords.Count > 8) recentWords.RemoveAt(0);
            if (S.Punctuation)
            {
                if (capitalizeNext || rng.NextDouble() < 0.08) word = char.ToUpperInvariant(word[0]) + word.Substring(1);
                capitalizeNext = false;
                if (punct.Length > 0 && rng.NextDouble() < 0.2)
                {
                    var p = punct[rng.Next(punct.Length)];
                    word += p;
                    if (p == "." || p == "!" || p == "?") capitalizeNext = true;
                }
            }
            outList.Add(word);
        }
        return outList;
    }

    // ---- Session control ----

    public void NewText()
    {
        timer?.Stop();
        recentWords.Clear();
        capitalizeNext = true;
        int n = S.Mode.IsTime() ? 90 : S.Mode.Limit();
        var text = string.Join(" ", MakeWords(n));
        if (S.Punctuation && S.Level == 4 && text.Length > 0 && ",:".Contains(text[^1])) text = text[..^1];
        Target = text.ToList();
        Reset();
        Relayout();
        Notify();
    }

    public void Restart()
    {
        timer?.Stop();
        Reset();
        Notify();
    }

    void Reset()
    {
        Phase = Phase.Idle;
        Elapsed = 0;
        Cursor = 0;
        States = Enumerable.Repeat(CharState.Pending, Target.Count).ToList();
        Keystrokes = ErrorCount = CorrectCount = 0;
        CursorError = false;
        Result = null;
        lastKeyTime = null;
        lastWasCorrect = false;
        sessionKeys.Clear();
        Flash.Clear();
    }

    void ExtendIfNeeded()
    {
        if (!S.Mode.IsTime() || Target.Count - Cursor >= 160) return;
        var more = " " + string.Join(" ", MakeWords(50));
        Target.AddRange(more);
        States.AddRange(Enumerable.Repeat(CharState.Pending, more.Length));
        Relayout();
    }

    public void SetMaxChars(int n)
    {
        int v = Math.Max(12, n);
        if (v == maxChars) return;
        maxChars = v;
        Relayout();
        Notify();
    }

    void Relayout()
    {
        var o = new List<(int, int)>();
        int n = Target.Count, i = 0, lineStart = 0, lastBreak = -1;
        while (i < n)
        {
            char ch = Target[i];
            if (ch != ' ' && i - lineStart >= maxChars)
            {
                if (lastBreak > lineStart) { o.Add((lineStart, lastBreak)); lineStart = lastBreak; }
                else { o.Add((lineStart, i)); lineStart = i; }
                lastBreak = -1;
                i = lineStart;
                continue;
            }
            if (ch == ' ') lastBreak = i + 1;
            i++;
        }
        if (lineStart < n) o.Add((lineStart, n));
        Lines = o;
    }

    public int LineIndex(int cursor)
    {
        for (int i = 0; i < Lines.Count; i++) if (cursor < Lines[i].End) return i;
        return Math.Max(0, Lines.Count - 1);
    }

    // ---- Input ----

    public (int Code, bool Shift)? TargetKey =>
        Phase == Phase.Finished || Cursor >= Target.Count ? null
        : Layout.Reverse.TryGetValue(Target[Cursor], out var k) ? k : null;

    /// Shift that should be pressed (the one opposite to the typing hand).
    public int? TargetShiftCode
    {
        get
        {
            var k = TargetKey;
            if (k == null || !k.Value.Shift || !Sc.FingerOf.TryGetValue(k.Value.Code, out var f)) return null;
            return f.IsLeft() ? Sc.RShift : Sc.LShift;
        }
    }

    public enum Special { None, Escape, Tab, Enter, Backspace }

    /// Returns true when the key was consumed.
    public bool HandleSpecial(Special sp)
    {
        switch (sp)
        {
            case Special.Escape: Restart(); return true;
            case Special.Tab: NewText(); return true;
            case Special.Enter: if (Phase == Phase.Finished) NewText(); return true;
            case Special.Backspace:
                if (Phase != Phase.Finished && !S.Strict && Cursor > 0)
                {
                    Cursor--;
                    if (States[Cursor] == CharState.Correct) CorrectCount--;
                    States[Cursor] = CharState.Pending;
                    CursorError = false;
                    Notify();
                }
                return true;
        }
        return false;
    }

    public bool HandleKey(int code, bool shift)
    {
        var chOpt = Layout.Character(code, shift);
        if (chOpt == null) return false;
        char ch = chOpt.Value;
        if (Phase == Phase.Finished || Cursor >= Target.Count) return true;

        double now = Now();
        if (Phase == Phase.Idle)
        {
            Phase = Phase.Running;
            startTime = now;
            timer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick -= Tick;
            timer.Tick += Tick;
            timer.Start();
        }
        char expected = Target[Cursor];
        Keystrokes++;
        if (ch == expected)
        {
            double? latency = null;
            if (lastKeyTime is double last && lastWasCorrect)
            {
                double d = (now - last) * 1000;
                if (d < 2500) latency = d;
            }
            Record(expected, true, latency);
            States[Cursor] = CharState.Correct;
            CorrectCount++;
            Cursor++;
            CursorError = false;
            lastWasCorrect = true;
            FlashKey(code, true);
        }
        else
        {
            ErrorCount++;
            Record(expected, false, null);
            lastWasCorrect = false;
            FlashKey(code, false);
            if (S.Strict) CursorError = true;
            else { States[Cursor] = CharState.Wrong; Cursor++; }
        }
        lastKeyTime = now;
        ExtendIfNeeded();
        if (Cursor >= Target.Count) Finish();
        Notify();
        return true;
    }

    void FlashKey(int code, bool ok)
    {
        Flash[code] = ok;
        int token = (flashToken.TryGetValue(code, out var t) ? t : 0) + 1;
        flashToken[code] = token;
        var dt = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        dt.Tick += (_, _) =>
        {
            dt.Stop();
            if (flashToken[code] == token) { Flash.Remove(code); Notify(); }
        };
        dt.Start();
    }

    void Tick(object sender, EventArgs e)
    {
        if (Phase != Phase.Running) return;
        Elapsed = Now() - startTime;
        if (S.Mode.IsTime() && Elapsed >= S.Mode.Limit())
        {
            Elapsed = S.Mode.Limit();
            Finish();
        }
        Notify();
    }

    void Finish()
    {
        if (Phase != Phase.Running) return;
        timer?.Stop();
        Phase = Phase.Finished;
        double dur;
        if (S.Mode.IsTime()) dur = S.Mode.Limit();
        else dur = Math.Max((lastKeyTime ?? startTime) - startTime, 0.5);
        Elapsed = dur;
        double cpm = CorrectCount * 60 / dur;
        double acc = Keystrokes > 0 ? (double)(Keystrokes - ErrorCount) / Keystrokes * 100 : 100;
        double bl = LatencyBaseline();
        var weak = sessionKeys
            .Select(k => (k, st: k.Length > 0 ? Stat(k[0]) : null))
            .Where(x => x.st != null && x.st.Attempts >= 2 && x.k != " ")
            .Select(x => (x.k, w: Weakness(x.k[0], bl), x.st))
            .Where(x => x.w > 0.15)
            .OrderByDescending(x => x.w)
            .Take(3)
            .Select(x => new WeakKey(x.k, (int)Math.Round(x.st.Latency), (int)Math.Round(x.st.ErrRate * 100)))
            .ToList();
        double prevBest = Store.Progress.Sessions
            .Where(s => s.Language == Language && s.Level == S.Level && s.Mode == S.Mode)
            .Select(s => s.Wpm).DefaultIfEmpty(0).Max();
        double wpm = cpm / 5;
        Result = new SessionResult(wpm, cpm, acc, dur, ErrorCount, Keystrokes, weak,
            wpm > prevBest && prevBest > 0, S.Level < 4 && acc >= 95 && wpm >= 20);
        if (Keystrokes >= 5)
        {
            Store.Progress.Sessions.Add(new SessionRecord
            {
                Date = DateTime.Now, Language = Language, Level = S.Level, Mode = S.Mode, Strict = S.Strict,
                Wpm = wpm, Cpm = cpm, Accuracy = acc, Seconds = dur,
            });
            if (Store.Progress.Sessions.Count > 500)
                Store.Progress.Sessions.RemoveRange(0, Store.Progress.Sessions.Count - 500);
        }
        Store.Save();
        StatsRevision++;
    }

    public void ResetStats()
    {
        Store.Reset();
        StatsRevision++;
        NewText();
    }

    // ---- Derived live metrics ----

    public double LiveCpm => Elapsed > 0.8 ? CorrectCount * 60 / Elapsed : 0;
    public double LiveWpm => LiveCpm / 5;
    public double LiveAccuracy => Keystrokes > 0 ? (double)(Keystrokes - ErrorCount) / Keystrokes * 100 : 100;
    public int WordsDone { get { int c = 0; for (int i = 0; i < Cursor; i++) if (Target[i] == ' ') c++; return c; } }
}
