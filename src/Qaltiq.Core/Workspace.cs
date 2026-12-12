using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Qaltiq.Core;

public enum CalculatorMode { Standard, Scientific, Combined, Programmer, Graph, Converter, Dates }

public sealed record Preferences(
    bool SaveHistory = true, bool SaveMemory = true, string Language = "fr", string Theme = "system",
    string Accent = "", int Density = 0, bool Topmost = false, bool Compact = false,
    int Precision = 15, AngleUnit Angle = AngleUnit.Deg, CalculatorMode Mode = CalculatorMode.Standard,
    double? Left = null, double? Top = null, double? Width = null, double? Height = null,
    double? HistoryWidth = null, int Radius = 10, int FontSize = 14, bool ReduceMotion = false,
    Shortcuts? ShortcutKeys = null, string CanvasColor = "", string Typeface = "system",
    int CanvasOpacity = 88, bool Blur = true)
{
    public static bool Valid(Preferences? p) => p is not null
        && p.Language is "fr" or "en"
        && p.Theme is "system" or "light" or "dark" or "graphite" or "midnight" or "ocean" or "glass" or "custom"
        && ValidColor(p.Accent) && ValidColor(p.CanvasColor)
        && p.Typeface is "system" or "serif" or "mono" && p.CanvasOpacity is >= 70 and <= 100
        && p.Density is >= -1 and <= 1 && p.Precision is >= 1 and <= 17 && p.Radius is >= 0 and <= 28
        && p.FontSize is >= 12 and <= 22 && Enum.IsDefined(p.Angle) && Enum.IsDefined(p.Mode)
        && Position(p.Left) && Position(p.Top)
        && (p.Width is null or >= 300 and <= 8000) && (p.Height is null or >= 320 and <= 8000)
        && (p.HistoryWidth is null or >= 220 and <= 800)
        && (p.ShortcutKeys is null || (Shortcuts.TryCreate(p.ShortcutKeys.Values(), out var normalized) && p.ShortcutKeys == normalized));

    private static bool Position(double? position) => position is null or >= -32000 and <= 32000;
    private static bool ValidColor(string? color) => color is not null && (color.Length == 0
        || color.Length == 7 && color[0] == '#' && color.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0);
}

public sealed record HistoryEntry(Guid Id, string Expression, string Result, DateTimeOffset Created,
    DateTimeOffset Updated, CalculatorMode Mode, CalculationSettings Settings, bool Favorite = false,
    bool Pinned = false, string Note = "");
public sealed record MemoryEntry(Guid Id, string Name, string Value);
public sealed record ConversionPair(string Category, string From, string To);
public sealed record ConversionEntry(ConversionPair Pair, decimal Value, decimal Result, DateTimeOffset Created);
public sealed record WorkspaceData(int Version, Preferences Settings, List<HistoryEntry> History, List<MemoryEntry> Memory,
    List<ConversionPair>? ConversionFavorites = null, List<ConversionEntry>? ConversionHistory = null)
{
    public static WorkspaceData Empty() => new(1, new(), [], []);
}

public static class WorkspaceFiles
{
    public const int HistoryLimit = 2000;
    public const int MemoryLimit = 64;
    private const int FileLimit = 64 * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        MaxDepth = 20,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static WorkspaceData Load(string path, out string? recovery)
    {
        recovery = null;
        if (!File.Exists(path) && !File.Exists(path + ".bak")) return WorkspaceData.Empty();
        try { return Read<WorkspaceData>(path, Valid); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            recovery = "recovered";
            try { return Read<WorkspaceData>(path + ".bak", Valid); }
            catch (Exception backup) when (backup is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
            {
                recovery = "recoveryFailed";
                return WorkspaceData.Empty();
            }
        }
    }

    public static void Save(string path, WorkspaceData data, bool refreshBackup = true)
    {
        if (!Valid(data)) throw new InvalidDataException("workspace");
        if (!data.Settings.SaveHistory || !data.Settings.SaveMemory) refreshBackup = false;
        Atomic(path, JsonSerializer.SerializeToUtf8Bytes(data, Json), refreshBackup,
            purgeBackup: !data.Settings.SaveHistory || !data.Settings.SaveMemory);
    }

    public static Preferences ImportPreferences(string path) => Read<Preferences>(path, Preferences.Valid);
    public static void ExportPreferences(string path, Preferences preferences) =>
        Atomic(path, JsonSerializer.SerializeToUtf8Bytes(preferences, Json));

    public static List<HistoryEntry> ImportHistory(string path) => Read<List<HistoryEntry>>(path, ValidHistory);

    public static void ExportHistory(string path, IReadOnlyList<HistoryEntry> history)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".json":
                Atomic(path, JsonSerializer.SerializeToUtf8Bytes(history, Json));
                break;
            case ".csv":
                var csv = new StringBuilder("Expression,Result,Created,Updated,Mode,Angle,Precision,RandomSeed,Favorite,Pinned,Note\r\n");
                foreach (var e in history)
                    csv.AppendJoin(',', Csv(e.Expression), Csv(e.Result), Csv(e.Created.ToString("O")),
                        Csv(e.Updated.ToString("O")), e.Mode.ToString(), e.Settings.Angle.ToString(),
                        e.Settings.Precision.ToString(CultureInfo.InvariantCulture),
                        e.Settings.RandomSeed?.ToString(CultureInfo.InvariantCulture) ?? "", e.Favorite.ToString(),
                        e.Pinned.ToString(), Csv(e.Note)).Append("\r\n");
                Atomic(path, Encoding.UTF8.GetBytes(csv.ToString()));
                break;
            case ".txt":
                Atomic(path, Encoding.UTF8.GetBytes(string.Join(Environment.NewLine, history.Select(e =>
                    $"{e.Created:O}  {e.Expression} = {e.Result}  [{e.Mode}, {e.Settings.Angle}, G{e.Settings.Precision}]"
                    + (e.Settings.RandomSeed is { } seed ? $"  seed={seed}" : "")
                    + (e.Note.Length == 0 ? "" : Environment.NewLine + e.Note)))));
                break;
            default:
                throw new InvalidDataException("format");
        }
    }

    private static string Csv(string value)
    {
        // Spreadsheet consumers may interpret quoted fields as formulas after trimming whitespace.
        var start = value.AsSpan().TrimStart();
        if (value.StartsWith('\t') || value.StartsWith('\r') || value.StartsWith('\n')
            || (!start.IsEmpty && start[0] is '=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠'))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static T Read<T>(string path, Func<T?, bool> validate) where T : class
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > FileLimit) throw new InvalidDataException("size");
        var value = JsonSerializer.Deserialize<T>(file, Json);
        return value is not null && validate(value) ? value : throw new InvalidDataException("format");
    }

    private static bool Valid(WorkspaceData? data) => data is { Version: 1 } && Preferences.Valid(data.Settings)
        && ValidHistory(data.History) && data.Memory is { Count: <= MemoryLimit }
        && data.Memory.All(m => m is { Id: var id, Name.Length: > 0 and <= 80, Value.Length: > 0 and <= 4096 }
            && id != Guid.Empty && IsNumeric(m.Value))
        && data.Memory.Select(m => m.Id).Distinct().Count() == data.Memory.Count
        && (data.ConversionFavorites is null || (data.ConversionFavorites.Count <= 100 && data.ConversionFavorites.All(ValidPair)))
        && (data.ConversionHistory is null || (data.ConversionHistory.Count <= 200
            && data.ConversionHistory.All(e => e is not null && e.Created != default && ValidPair(e.Pair))));

    private static bool ValidPair(ConversionPair? pair) => pair is not null
        && Conversions.Categories.Any(c => c.Id == pair.Category
            && c.Units.Any(u => u.Symbol == pair.From) && c.Units.Any(u => u.Symbol == pair.To));

    internal static bool IsNumeric(string value)
    {
        if (!value.All(c => char.IsAsciiDigit(c) || c is '+' or '-' or '.' or 'E' or 'e')) return false;
        try { _ = Number.Parse(value); return true; }
        catch (ArithmeticException) { return false; }
    }

    private static bool ValidHistory(List<HistoryEntry>? history) => history is { Count: <= HistoryLimit }
        && history.All(e => e is { Id: var id, Expression.Length: > 0 and <= Calculator.MaxExpressionLength,
            Result.Length: > 0 and <= 4300, Note.Length: <= 4096, Settings.Precision: >= 1 and <= 17 }
            && id != Guid.Empty && e.Created != default && e.Updated >= e.Created && Enum.IsDefined(e.Mode)
            && Enum.IsDefined(e.Settings.Angle) && IsNumeric(e.Result))
        && history.Select(e => e.Id).Distinct().Count() == history.Count;

    private static void Atomic(string path, byte[] contents, bool backup = false, bool purgeBackup = false)
    {
        if (contents.Length > FileLimit) throw new InvalidDataException("size");
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(contents);
                file.Flush(flushToDisk: true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, backup ? path + ".bak" : null);
            else File.Move(temporary, path);
            if (purgeBackup) File.Delete(path + ".bak");
        }
        finally { File.Delete(temporary); }
    }
}
