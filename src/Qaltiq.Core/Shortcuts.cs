namespace Qaltiq.Core;

public sealed record Shortcuts(
    string History = "Ctrl+H", string Memory = "Ctrl+M", string Settings = "Ctrl+,", string Theme = "Ctrl+Shift+T",
    string Standard = "Ctrl+1", string Scientific = "Ctrl+2", string Combined = "Ctrl+3",
    string Programmer = "Ctrl+4", string Graph = "Ctrl+5", string Converter = "Ctrl+6", string Dates = "Ctrl+7")
{
    public const int Count = 11;

    public string[] Values() =>
        [History, Memory, Settings, Theme, Standard, Scientific, Combined, Programmer, Graph, Converter, Dates];

    public static bool TryCreate(IReadOnlyList<string> values, out Shortcuts? shortcuts)
    {
        shortcuts = null;
        if (values.Count != Count) return false;
        var normalized = values.Select(Normalize).ToArray();
        if (normalized.OfType<string>().Distinct().Count() != Count) return false;
        shortcuts = new(normalized[0]!, normalized[1]!, normalized[2]!, normalized[3]!, normalized[4]!, normalized[5]!,
            normalized[6]!, normalized[7]!, normalized[8]!, normalized[9]!, normalized[10]!);
        return true;
    }

    private static string? Normalize(string? shortcut)
    {
        var value = shortcut?.Trim().ToUpperInvariant();
        if (value is null || !value.StartsWith("CTRL+", StringComparison.Ordinal)) return null;
        var key = value[5..];
        var shifted = key.StartsWith("SHIFT+", StringComparison.Ordinal);
        if (shifted) key = key[6..];
        if (key.Length == 1 && (char.IsAsciiLetterOrDigit(key[0]) || key == ","))
        {
            if (!shifted && key[0] is 'A' or 'C' or 'V' or 'X' or 'Y' or 'Z') return null;
        }
        else if (!key.StartsWith('F') || !int.TryParse(key.AsSpan(1), out var number) || number is < 2 or > 12
            || key != "F" + number) return null;
        return (shifted ? "Ctrl+Shift+" : "Ctrl+") + key;
    }
}
