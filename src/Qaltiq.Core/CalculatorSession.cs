namespace Qaltiq.Core;

public sealed class CalculatorSession(WorkspaceData data)
{
    private readonly Stack<List<HistoryEntry>> undo = new();
    private readonly Stack<List<HistoryEntry>> redo = new();

    public Preferences Settings { get; set; } = data.Settings;
    public List<HistoryEntry> History { get; private set; } = data.History;
    public List<MemoryEntry> Memory { get; } = data.Memory;
    public List<ConversionPair> ConversionFavorites { get; } = data.ConversionFavorites ?? [];
    public List<ConversionEntry> ConversionHistory { get; } = data.ConversionHistory ?? [];
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    public void ForgetHistory()
    {
        History.Clear();
        ConversionHistory.Clear();
        undo.Clear();
        redo.Clear();
    }

    public WorkspaceData Snapshot() => new(1, Settings,
        Settings.SaveHistory ? [.. History] : [], Settings.SaveMemory ? [.. Memory] : [], [.. ConversionFavorites],
        Settings.SaveHistory ? [.. ConversionHistory] : []);

    public HistoryEntry? Record(string expression, Calculation result, CalculationSettings options, HistoryEntry? original = null)
    {
        if (result.Value is not { } value || !Settings.SaveHistory) return null;
        if (original is null && History.Count >= WorkspaceFiles.HistoryLimit && History.All(h => h.Pinned)) return null;
        var now = DateTimeOffset.UtcNow;
        var entry = original is null
            ? new(Guid.NewGuid(), expression, value, now, now, Settings.Mode, options)
            : original with { Expression = expression, Result = value, Updated = now < original.Created ? original.Created : now,
                Mode = Settings.Mode, Settings = options };
        Change(items =>
        {
            var index = items.FindIndex(h => h.Id == entry.Id);
            if (index >= 0) items[index] = entry;
            else items.Insert(0, entry);
            if (items.Count > WorkspaceFiles.HistoryLimit)
            {
                var oldest = items.Where(h => !h.Pinned && h.Id != entry.Id).MinBy(h => h.Created);
                if (oldest is not null) items.Remove(oldest);
            }
        });
        return entry;
    }

    public void Edit(HistoryEntry entry) => Change(items =>
    {
        var index = items.FindIndex(h => h.Id == entry.Id);
        if (index >= 0) items[index] = entry;
    });

    public void Duplicate(HistoryEntry entry)
    {
        if (History.Count >= WorkspaceFiles.HistoryLimit) throw new InvalidOperationException("historyFull");
        var now = DateTimeOffset.UtcNow;
        Change(items => items.Insert(0, entry with { Id = Guid.NewGuid(), Created = now, Updated = now }));
    }

    public void Remove(IReadOnlySet<Guid> identifiers) =>
        Change(items => items.RemoveAll(h => identifiers.Contains(h.Id)));

    public void Import(IEnumerable<HistoryEntry> entries)
    {
        var ids = History.Select(h => h.Id).ToHashSet();
        var incoming = entries.Where(h => ids.Add(h.Id)).ToList();
        if (History.Count + incoming.Count > WorkspaceFiles.HistoryLimit) throw new InvalidDataException("historyFull");
        if (incoming.Count > 0) Change(items => items.InsertRange(0, incoming));
    }

    private void Change(Action<List<HistoryEntry>> update)
    {
        if (undo.Count == 32)
        {
            var recent = undo.Take(31).Reverse().ToArray();
            undo.Clear();
            foreach (var state in recent) undo.Push(state);
        }
        undo.Push([.. History]);
        redo.Clear();
        update(History);
    }

    public void Undo() => Restore(undo, redo);
    public void Redo() => Restore(redo, undo);

    private void Restore(Stack<List<HistoryEntry>> source, Stack<List<HistoryEntry>> destination)
    {
        if (source.TryPop(out var previous))
        {
            destination.Push(History);
            History = previous;
        }
    }

    public bool StoreMemory(Guid? id, string value, char operation)
    {
        if (value.Length > Calculator.MaxExpressionLength || !WorkspaceFiles.IsNumeric(value)) return false;
        var index = Memory.FindIndex(m => m.Id == id);
        if (index < 0 && Memory.Count >= WorkspaceFiles.MemoryLimit) return false;
        var existing = index < 0 ? new MemoryEntry(Guid.NewGuid(), $"M {Memory.Count + 1}", "0") : Memory[index];
        var result = value;
        try
        {
            if (operation is '+' or '-')
                result = Number.Apply(operation, Number.Parse(existing.Value), Number.Parse(value)).Format(17);
        }
        catch (ArithmeticException) { return false; }
        if (result.Length > Calculator.MaxExpressionLength) return false;
        var updated = existing with { Value = result };
        if (index < 0) Memory.Add(updated);
        else Memory[index] = updated;
        return true;
    }
}
