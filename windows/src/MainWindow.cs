using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace TouchTypePro;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--selftest")) return SelfTest.Run();
        var app = new Application();
        return app.Run(new MainWindow());
    }
}

static class Pal
{
    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    public static SolidColorBrush B(string hex) => Frozen(new SolidColorBrush(C(hex)));
    public static SolidColorBrush Frozen(SolidColorBrush b) { b.Freeze(); return b; }

    public static readonly Brush Bg = B("#1E1F24"), Text = B("#E8E8EC"), Pending = B("#6B6E78"), Wrong = B("#FF6B6B"),
        Accent = B("#4DA3FF"), Good = B("#5ED39A"), Dim = B("#8A8D98"), Panel = B("#272830"), PlainKey = B("#25262C");

    public static Brush Finger(Finger f)
    {
        int d = f.IsLeft() ? 0 : 10;
        return f.Kind() switch
        {
            0 => B(d == 0 ? "#5A4A78" : "#654F86"),
            1 => B(d == 0 ? "#3F5A7A" : "#466588"),
            2 => B(d == 0 ? "#3E6B55" : "#467862"),
            3 => B(d == 0 ? "#7A5E3E" : "#886A44"),
            _ => B("#3A3D45"),
        };
    }

    public static Brush Heat(double w, bool seen, double alpha)
    {
        if (!seen) return new SolidColorBrush(Color.FromArgb((byte)(alpha * 120), 150, 150, 160));
        double t = Math.Min(Math.Max(w, 0), 1.5) / 1.5;
        double hue = 120 - 120 * t; // green → red
        var c = FromHsv(hue, 0.55, 0.85);
        return new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B));
    }

    static Color FromHsv(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c, r, g, b;
        if (h < 60) (r, g, b) = (c, x, 0); else if (h < 120) (r, g, b) = (x, c, 0); else (r, g, b) = (0, c, x);
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}

public class MainWindow : Window
{
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);

    readonly Trainer t;
    const double U = 50;

    ComboBox langBox, levelBox, modeBox;
    CheckBox strictBox, punctBox;
    StackPanel lettersRow;
    TextBlock mCpm, mWpm, mAcc, mProg, mProgLabel;
    Grid typingHost;
    StackPanel linesPanel;
    Border resultCard;
    Canvas kbCanvas;
    readonly Dictionary<int, Border> keyBorders = new();
    readonly Dictionary<int, Brush> keyBase = new();
    Lang builtLang = (Lang)(-1);
    string lettersCacheKey = "";
    bool updatingControls;
    double charW;

    public MainWindow()
    {
        t = new Trainer(new Store(), DetectLanguage);
        Title = "TouchTypePro";
        Width = 940; Height = 820; MinWidth = 860; MinHeight = 760;
        Background = Pal.Bg; Foreground = Pal.Text;
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        charW = new FormattedText("W", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Consolas"), 30, Brushes.White, 1.0).Width;
        BuildUi();

        t.Changed += Refresh;
        PreviewKeyDown += OnKeyDown;
        PreviewKeyUp += (_, _) => { UpdateShift(); Refresh(); };
        Activated += (_, _) => t.RefreshAutoLanguage();
        Deactivated += (_, _) => { t.ShiftLeft = t.ShiftRight = false; Refresh(); };
        Closing += (_, _) => t.Store.Save();
        Refresh();
    }

    static Lang? DetectLanguage()
    {
        try
        {
            var name = InputLanguageManager.Current.CurrentInputLanguage.TwoLetterISOLanguageName;
            return name switch { "ru" => Lang.Ru, "uk" => Lang.Uk, "en" => Lang.En, _ => null };
        }
        catch { return null; }
    }

    // ---------- Input ----------

    void UpdateShift()
    {
        t.ShiftLeft = Keyboard.IsKeyDown(Key.LeftShift);
        t.ShiftRight = Keyboard.IsKeyDown(Key.RightShift);
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        UpdateShift();
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.ImeProcessed) key = e.ImeProcessedKey;
        var mods = Keyboard.Modifiers;
        // Let Ctrl/Alt shortcuts (Alt+F4 …) through, except AltGr (Ctrl+Alt).
        bool altGr = mods.HasFlag(ModifierKeys.Control) && mods.HasFlag(ModifierKeys.Alt);
        if (!altGr && (mods.HasFlag(ModifierKeys.Control) || mods.HasFlag(ModifierKeys.Alt))) return;

        switch (key)
        {
            case Key.Escape: e.Handled = t.HandleSpecial(Trainer.Special.Escape); return;
            case Key.Tab: e.Handled = t.HandleSpecial(Trainer.Special.Tab); return;
            case Key.Enter: e.Handled = t.HandleSpecial(Trainer.Special.Enter); return;
            case Key.Back: e.Handled = t.HandleSpecial(Trainer.Special.Backspace); return;
            case Key.LeftShift: case Key.RightShift: case Key.LeftCtrl: case Key.RightCtrl:
            case Key.LeftAlt: case Key.RightAlt: case Key.CapsLock: return;
        }
        if (e.IsRepeat) { e.Handled = true; return; }
        int vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0) return;
        int sc = (int)MapVirtualKey((uint)vk, 0);
        bool shift = mods.HasFlag(ModifierKeys.Shift);
        if (t.HandleKey(sc, shift)) e.Handled = true;
    }

    // ---------- UI construction ----------

    ComboBox Combo(double width, params (string, object)[] items)
    {
        var cb = new ComboBox { Width = width, Focusable = false, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        foreach (var (label, tag) in items) cb.Items.Add(new ComboBoxItem { Content = label, Tag = tag, Focusable = false });
        return cb;
    }

    TextBlock Label(string text, double size, Brush brush, FontWeight? w = null) =>
        new() { Text = text, FontSize = size, Foreground = brush, FontWeight = w ?? FontWeights.Normal };

    void BuildUi()
    {
        var root = new StackPanel { Margin = new Thickness(32, 18, 32, 16) };
        Content = root;

        // controls
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        langBox = Combo(80, ("Auto", LangChoice.Auto), ("EN", LangChoice.En), ("RU", LangChoice.Ru), ("UK", LangChoice.Uk));
        levelBox = Combo(150, ("1 · домашний ряд", 1), ("2 · + верхний ряд", 2), ("3 · все буквы", 3), ("4 · слова", 4));
        modeBox = Combo(90, ("30 с", RoundMode.T30), ("60 с", RoundMode.T60), ("25 слов", RoundMode.W25), ("50 слов", RoundMode.W50));
        strictBox = new CheckBox { Content = "Строгий", Focusable = false, Foreground = Pal.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0),
            ToolTip = "Курсор не идёт дальше, пока не нажата верная клавиша" };
        punctBox = new CheckBox { Content = "Aa ,.", Focusable = false, Foreground = Pal.Text, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Заглавные буквы и пунктуация (уровень 4)" };
        langBox.SelectionChanged += (_, _) => { if (!updatingControls && langBox.SelectedItem is ComboBoxItem i) { var v = (LangChoice)i.Tag; t.Update(s => s with { Lang = v }); } };
        levelBox.SelectionChanged += (_, _) => { if (!updatingControls && levelBox.SelectedItem is ComboBoxItem i) { var v = (int)i.Tag; t.Update(s => s with { Level = v }); } };
        modeBox.SelectionChanged += (_, _) => { if (!updatingControls && modeBox.SelectedItem is ComboBoxItem i) { var v = (RoundMode)i.Tag; t.Update(s => s with { Mode = v }); } };
        strictBox.Click += (_, _) => t.Update(s => s with { Strict = strictBox.IsChecked == true });
        punctBox.Click += (_, _) => t.Update(s => s with { Punctuation = punctBox.IsChecked == true });
        foreach (UIElement el in new UIElement[] { langBox, levelBox, modeBox, strictBox, punctBox }) left.Children.Add(el);
        var statsBtn = new Button { Content = "Статистика", Focusable = false, Padding = new Thickness(12, 3, 12, 3) };
        statsBtn.Click += (_, _) => new StatsWindow(t) { Owner = this }.ShowDialog();
        DockPanel.SetDock(statsBtn, Dock.Right);
        bar.Children.Add(statsBtn);
        bar.Children.Add(left);
        root.Children.Add(bar);

        lettersRow = new StackPanel { Orientation = Orientation.Horizontal, Height = 28, Margin = new Thickness(0, 0, 0, 8) };
        root.Children.Add(lettersRow);

        // metrics
        var metrics = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 14) };
        (mCpm, _) = Metric(metrics, "зн/мин");
        (mWpm, _) = Metric(metrics, "слов/мин");
        (mAcc, _) = Metric(metrics, "точность");
        (mProg, mProgLabel) = Metric(metrics, "осталось");
        root.Children.Add(metrics);

        // typing area / result
        typingHost = new Grid { Height = 190, Margin = new Thickness(0, 0, 0, 10) };
        linesPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        typingHost.Children.Add(linesPanel);
        typingHost.SizeChanged += (_, e) => t.SetMaxChars((int)(e.NewSize.Width / charW) - 2);
        resultCard = new Border { Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Visibility = Visibility.Collapsed };
        typingHost.Children.Add(resultCard);
        root.Children.Add(typingHost);

        var hint = Label("Tab — новый текст   ·   Esc — заново   ·   Backspace — исправить", 12, Pal.Pending);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.Margin = new Thickness(0, 0, 0, 14);
        root.Children.Add(hint);

        kbCanvas = new Canvas { Width = U * 15, Height = U * 5, HorizontalAlignment = HorizontalAlignment.Center };
        root.Children.Add(kbCanvas);
    }

    (TextBlock, TextBlock) Metric(Panel host, string label)
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var v = Label("0", 34, Pal.Text, FontWeights.Light);
        v.HorizontalAlignment = HorizontalAlignment.Center;
        var l = Label(label, 12, Pal.Dim);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(v); sp.Children.Add(l);
        host.Children.Add(sp);
        return (v, l);
    }

    // ---------- Keyboard ----------

    Border AddKey(double x, double y, double w, string top, string main, Brush fill, int? code, bool bump = false)
    {
        var inner = new Grid();
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        if (top != null) sp.Children.Add(new TextBlock { Text = top, FontSize = 10, Foreground = Pal.Dim, HorizontalAlignment = HorizontalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = main, FontSize = 16, FontWeight = FontWeights.Medium, Foreground = Pal.Text, HorizontalAlignment = HorizontalAlignment.Center });
        inner.Children.Add(sp);
        if (bump)
            inner.Children.Add(new Border { Width = 14, Height = 2.5, CornerRadius = new CornerRadius(1), Background = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6) });
        var b = new Border
        {
            Width = w * U - 6, Height = U - 6, CornerRadius = new CornerRadius(8), Background = fill, Child = inner,
            BorderBrush = Pal.Panel, BorderThickness = new Thickness(0.5), RenderTransformOrigin = new Point(0.5, 0.5),
        };
        Canvas.SetLeft(b, x + 3); Canvas.SetTop(b, y + 3);
        kbCanvas.Children.Add(b);
        if (code is int c) { keyBorders[c] = b; keyBase[c] = fill; }
        return b;
    }

    void BuildKeyboard()
    {
        kbCanvas.Children.Clear(); keyBorders.Clear(); keyBase.Clear();
        var L = t.Layout;
        builtLang = L.Language;
        void Letter(KeyDef k, double x, double y, double w)
        {
            bool isLetter = char.IsLetter(k.Normal);
            AddKey(x, y, w, isLetter ? null : k.Shifted.ToString(), isLetter ? k.Normal.ToString().ToUpperInvariant() : k.Normal.ToString(),
                   Pal.Finger(k.Finger), k.Code, k.Code == 0x21 || k.Code == 0x24);
        }
        double xx = 0;
        foreach (var k in L.Rows[0]) { Letter(k, xx, 0, 1); xx += U; }
        AddKey(xx, 0, 2, null, "⌫", Pal.PlainKey, null);
        xx = 0; AddKey(0, U, 1.5, null, "⇥", Pal.PlainKey, null); xx = 1.5 * U;
        for (int i = 0; i < L.Rows[1].Length; i++) { double w = i == 12 ? 1.5 : 1; Letter(L.Rows[1][i], xx, U, w); xx += w * U; }
        AddKey(0, 2 * U, 1.75, null, "⇪", Pal.PlainKey, null); xx = 1.75 * U;
        foreach (var k in L.Rows[2]) { Letter(k, xx, 2 * U, 1); xx += U; }
        AddKey(xx, 2 * U, 2.25, null, "⏎", Pal.PlainKey, null);
        AddKey(0, 3 * U, 2.25, null, "⇧", Pal.Finger(Finger.LPinky), Sc.LShift); xx = 2.25 * U;
        foreach (var k in L.Rows[3]) { Letter(k, xx, 3 * U, 1); xx += U; }
        AddKey(xx, 3 * U, 2.75, null, "⇧", Pal.Finger(Finger.RPinky), Sc.RShift);
        AddKey(4.375 * U, 4 * U, 6.25, null, "", Pal.Finger(Finger.Thumb), Sc.Space);
    }

    // ---------- Refresh ----------

    void Refresh()
    {
        if (builtLang != t.Layout.Language) BuildKeyboard();

        updatingControls = true;
        Select(langBox, t.S.Lang); Select(levelBox, t.S.Level); Select(modeBox, t.S.Mode);
        strictBox.IsChecked = t.S.Strict;
        punctBox.IsChecked = t.S.Punctuation && t.S.Level == 4;
        punctBox.IsEnabled = t.S.Level == 4;
        updatingControls = false;

        RefreshLetters();

        mCpm.Text = ((int)Math.Round(t.LiveCpm)).ToString();
        mWpm.Text = ((int)Math.Round(t.LiveWpm)).ToString();
        mAcc.Text = $"{t.LiveAccuracy:0}%";
        if (t.S.Mode.IsTime()) { mProg.Text = Math.Max(0, (int)Math.Ceiling(t.S.Mode.Limit() - t.Elapsed)).ToString(); mProgLabel.Text = "осталось"; }
        else { mProg.Text = $"{t.WordsDone}/{t.S.Mode.Limit()}"; mProgLabel.Text = "слов"; }

        if (t.Result != null) { ShowResult(t.Result); resultCard.Visibility = Visibility.Visible; linesPanel.Visibility = Visibility.Collapsed; }
        else { resultCard.Visibility = Visibility.Collapsed; linesPanel.Visibility = Visibility.Visible; RenderLines(); }

        RefreshKeys();
    }

    static void Select(ComboBox cb, object tag)
    {
        foreach (ComboBoxItem i in cb.Items) if (Equals(i.Tag, tag)) { if (cb.SelectedItem != i) cb.SelectedItem = i; return; }
    }

    void RefreshLetters()
    {
        string key = $"{t.Language}{t.S.Level}{t.S.Punctuation}{t.StatsRevision}";
        if (key == lettersCacheKey) return;
        lettersCacheKey = key;
        lettersRow.Children.Clear();
        string title = t.S.Level switch
        {
            1 => "Уровень 1 · домашний ряд", 2 => "Уровень 2 · + верхний ряд", 3 => "Уровень 3 · все буквы",
            _ => "Уровень 4 · слова" + (t.S.Punctuation ? " · Aa ,." : ""),
        };
        var tb = Label(title, 12, Pal.Dim); tb.VerticalAlignment = VerticalAlignment.Center; tb.Margin = new Thickness(0, 0, 10, 0);
        lettersRow.Children.Add(tb);
        if (t.S.Level < 4)
            foreach (var c in t.Language.LevelLetters(t.S.Level))
            {
                var st = t.Stat(c);
                lettersRow.Children.Add(new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 5, 0),
                    Background = Pal.Heat(t.Weakness(c), (st?.Attempts ?? 0) >= 3, 0.35),
                    Child = new TextBlock { Text = c.ToString().ToUpperInvariant(), FontFamily = new FontFamily("Consolas"), FontSize = 12, FontWeight = FontWeights.SemiBold,
                        Foreground = Pal.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                });
            }
        else lettersRow.Children.Add(new TextBlock { Text = $"{WordBank.Words(t.Language).Length} частых слов", FontSize = 12, Foreground = Pal.Pending, VerticalAlignment = VerticalAlignment.Center });
    }

    void RenderLines()
    {
        linesPanel.Children.Clear();
        int cur = t.LineIndex(t.Cursor);
        int first = Math.Max(0, cur - 1);
        for (int li = first; li < Math.Min(t.Lines.Count, first + 3); li++)
        {
            var (s, e) = t.Lines[li];
            var tb = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 30, Height = 46, TextWrapping = TextWrapping.NoWrap };
            for (int i = s; i < e; i++)
            {
                var run = new System.Windows.Documents.Run(t.Target[i].ToString());
                switch (t.States[i])
                {
                    case CharState.Pending: run.Foreground = Pal.Pending; break;
                    case CharState.Correct: run.Foreground = Pal.Text; break;
                    default:
                        run.Foreground = Pal.Wrong;
                        if (t.Target[i] == ' ') run.Background = new SolidColorBrush(Color.FromArgb(80, 255, 107, 107));
                        break;
                }
                if (i == t.Cursor && t.Phase != Phase.Finished)
                {
                    run.Background = new SolidColorBrush(t.CursorError ? Color.FromArgb(80, 255, 107, 107) : Color.FromArgb(80, 77, 163, 255));
                    run.TextDecorations = TextDecorations.Underline;
                    if (t.CursorError) run.Foreground = Pal.Wrong;
                }
                tb.Inlines.Add(run);
            }
            linesPanel.Children.Add(tb);
        }
    }

    void ShowResult(SessionResult r)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();
        var big = new StackPanel { Orientation = Orientation.Horizontal };
        big.Children.Add(Label(((int)Math.Round(r.Wpm)).ToString(), 60, Pal.Text, FontWeights.Light));
        var unit = Label("слов/мин", 14, Pal.Dim); unit.VerticalAlignment = VerticalAlignment.Bottom; unit.Margin = new Thickness(8, 0, 0, 14);
        big.Children.Add(unit);
        left.Children.Add(big);
        left.Children.Add(Label($"{r.Cpm:0} зн/мин  ·  {r.Accuracy:0.0}% точность  ·  {r.Errors} ошибок  ·  {r.Seconds:0} с", 13, Pal.Dim));
        if (r.NewBest) left.Children.Add(Label("Новый рекорд", 13, Pal.Good, FontWeights.SemiBold));
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        if (r.SuggestNextLevel)
        {
            var up = new Button { Content = $"Точность отличная — уровень {t.S.Level + 1}", Focusable = false, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0) };
            up.Click += (_, _) => t.Update(s => s with { Level = s.Level + 1 });
            btns.Children.Add(up);
        }
        var next = new Button { Content = "Дальше (Tab)", Focusable = false, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0) };
        next.Click += (_, _) => t.NewText();
        var again = new Button { Content = "Повторить (Esc)", Focusable = false, Padding = new Thickness(10, 2, 10, 2) };
        again.Click += (_, _) => t.Restart();
        btns.Children.Add(next); btns.Children.Add(again);
        left.Children.Add(btns);
        grid.Children.Add(left);

        var right = new StackPanel { Margin = new Thickness(30, 0, 0, 0) };
        right.Children.Add(Label("Слабые клавиши", 12, Pal.Dim));
        if (r.Weak.Count == 0) right.Children.Add(Label("Явных слабых мест нет", 13, Pal.Pending));
        foreach (var w in r.Weak)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            row.Children.Add(new Border
            {
                Width = 40, Height = 34, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(50, 255, 107, 107)),
                Child = new TextBlock { Text = w.Char.ToUpperInvariant(), FontFamily = new FontFamily("Consolas"), FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Pal.Text,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
            var info = Label($"{w.LatencyMs} мс · ошибки {w.ErrorPct}%", 13, Pal.Dim);
            info.VerticalAlignment = VerticalAlignment.Center; info.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(info);
            right.Children.Add(row);
        }
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        resultCard.Child = grid;
    }

    void RefreshKeys()
    {
        var target = t.TargetKey;
        var tShift = t.TargetShiftCode;
        foreach (var (code, b) in keyBorders)
        {
            Brush fill = keyBase[code];
            if (t.Flash.TryGetValue(code, out var ok)) fill = ok ? Pal.Good : Pal.Wrong;
            else if ((code == Sc.LShift && t.ShiftLeft) || (code == Sc.RShift && t.ShiftRight)) fill = Pal.Accent;
            bool isTarget = (target?.Code == code) || tShift == code;
            b.Background = fill;
            b.BorderBrush = isTarget ? Pal.Accent : Pal.Panel;
            b.BorderThickness = new Thickness(isTarget ? 2.5 : 0.5);
            b.RenderTransform = isTarget ? new ScaleTransform(1.06, 1.06) : Transform.Identity;
            Panel.SetZIndex(b, isTarget ? 1 : 0);
        }
    }
}

class UniformGrid : System.Windows.Controls.Primitives.UniformGrid { }

public class StatsWindow : Window
{
    public StatsWindow(Trainer t)
    {
        Title = "Статистика";
        Width = 760; Height = 560; Background = Pal.Bg; Foreground = Pal.Text;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new StackPanel { Margin = new Thickness(24) };
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Children.Add(new TextBlock { Text = $"Статистика · {t.Language.FullName()}", FontSize = 18, Margin = new Thickness(0, 0, 0, 12) });
        root.Children.Add(new TextBlock { Text = "Клавиши (зелёный — уверенно, красный — слабое место)", Foreground = Pal.Dim, Margin = new Thickness(0, 0, 0, 6) });
        for (int r = 0; r < 4; r++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            foreach (var k in t.Layout.Rows[r])
            {
                if (!(char.IsLetter(k.Normal) || r >= 2)) continue;
                var st = t.Stat(k.Normal);
                row.Children.Add(new Border
                {
                    Width = 40, Height = 32, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 4, 0),
                    Background = Pal.Heat(t.Weakness(k.Normal), (st?.Attempts ?? 0) >= 3, 0.45),
                    ToolTip = st == null ? "нет данных" : $"{st.Hits} верно, {st.Misses} ошибок, {st.Latency:0} мс",
                    Child = new TextBlock { Text = k.Normal.ToString().ToUpperInvariant(), FontFamily = new FontFamily("Consolas"), FontSize = 13, FontWeight = FontWeights.SemiBold,
                        Foreground = Pal.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                });
            }
            root.Children.Add(row);
        }
        root.Children.Add(new TextBlock { Text = "Последние сессии", Foreground = Pal.Dim, Margin = new Thickness(0, 16, 0, 6) });
        var sessions = t.Store.Progress.Sessions.AsEnumerable().Reverse().Take(12).ToList();
        if (sessions.Count == 0) root.Children.Add(new TextBlock { Text = "Пока нет сессий", Foreground = Pal.Pending });
        foreach (var s in sessions)
            root.Children.Add(new TextBlock
            {
                Text = $"{s.Date:dd.MM.yyyy HH:mm}   {s.Language.Title()} · ур.{s.Level} · {s.Mode.Title()}   {s.Wpm:0} WPM   {s.Accuracy:0.0}%" + (s.Strict ? "   строгий" : ""),
                FontFamily = new FontFamily("Consolas"), FontSize = 13, Margin = new Thickness(0, 2, 0, 2),
            });
        var foot = new DockPanel { Margin = new Thickness(0, 18, 0, 0) };
        var reset = new Button { Content = "Сбросить статистику…", Padding = new Thickness(10, 2, 10, 2) };
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Удалить всю статистику по буквам и историю сессий?", "TouchTypePro", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            { t.ResetStats(); Close(); }
        };
        DockPanel.SetDock(reset, Dock.Right);
        foot.Children.Add(reset);
        foot.Children.Add(new TextBlock { Text = $"Данные: {t.Store.Directory}", Foreground = Pal.Pending, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(foot);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
}
