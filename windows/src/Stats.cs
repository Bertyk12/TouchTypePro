using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TouchTypePro;

public enum LangChoice { Auto, En, Ru, Uk }
public enum RoundMode { T30, T60, W25, W50 }

public static class RoundModeExt
{
    public static bool IsTime(this RoundMode m) => m == RoundMode.T30 || m == RoundMode.T60;
    public static int Limit(this RoundMode m) => m switch { RoundMode.T30 => 30, RoundMode.T60 => 60, RoundMode.W25 => 25, _ => 50 };
    public static string Title(this RoundMode m) => m.IsTime() ? $"{m.Limit()} с" : $"{m.Limit()} слов";
}

public record Settings
{
    public LangChoice Lang { get; init; } = LangChoice.Auto;
    public int Level { get; init; } = 1;
    public RoundMode Mode { get; init; } = RoundMode.T30;
    public bool Strict { get; init; } = false;
    public bool Punctuation { get; init; } = false;
}

public class LetterStat
{
    public int Hits { get; set; }
    public int Misses { get; set; }
    /// EMA of inter-key delay, ms.
    public double Latency { get; set; }
    /// EMA of miss rate 0..1.
    public double ErrRate { get; set; }
    [JsonIgnore] public int Attempts => Hits + Misses;
}

public class SessionRecord
{
    public DateTime Date { get; set; }
    public Lang Language { get; set; }
    public int Level { get; set; }
    public RoundMode Mode { get; set; }
    public bool Strict { get; set; }
    public double Wpm { get; set; }
    public double Cpm { get; set; }
    public double Accuracy { get; set; }
    public double Seconds { get; set; }
}

public class Progress
{
    public Settings Settings { get; set; } = new();
    /// language code -> lower-cased key -> stat
    public Dictionary<string, Dictionary<string, LetterStat>> Letters { get; set; } = new();
    public List<SessionRecord> Sessions { get; set; } = new();
}

public class Store
{
    public readonly string Directory;
    public Progress Progress = new();
    string FilePath => Path.Combine(Directory, "progress.json");
    static readonly JsonSerializerOptions Opts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public Store(string directory = null)
    {
        Directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TouchTypePro");
        System.IO.Directory.CreateDirectory(Directory);
        Load();
    }

    void Load()
    {
        if (!File.Exists(FilePath)) return;
        try
        {
            var p = JsonSerializer.Deserialize<Progress>(File.ReadAllText(FilePath), Opts);
            if (p != null) Progress = p;
        }
        catch
        {
            // Corrupt file: keep a backup instead of silently overwriting it.
            try { File.Move(FilePath, Path.Combine(Directory, $"progress.corrupt-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.json")); } catch { }
        }
    }

    public void Save()
    {
        try
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Progress, Opts));
            File.Move(tmp, FilePath, true);
        }
        catch { }
    }

    public void Reset()
    {
        var s = Progress.Settings;
        Progress = new Progress { Settings = s };
        Save();
    }
}
