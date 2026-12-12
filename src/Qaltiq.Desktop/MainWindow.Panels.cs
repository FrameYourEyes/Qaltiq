using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;
using Qaltiq.Core;

namespace Qaltiq.Desktop;

public partial class MainWindow
{
    private sealed record HistoryRow(HistoryEntry Entry, string Meta);
    private sealed record MemoryRow(MemoryEntry Entry)
    {
        public string Label => $"{Entry.Name}   ·   {Entry.Value}";
    }

    private DataTemplate HistoryTemplate()
    {
        var stack = new FrameworkElementFactory(typeof(StackPanel));
        foreach (var (path, size, brush) in new[] {
            ("Entry.Expression", 13d, "Muted"), ("Entry.Result", 20d, "Ink"), ("Meta", 11d, "Muted") })
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding(path));
            text.SetResourceReference(TextBlock.ForegroundProperty, brush);
            text.SetValue(TextBlock.FontSizeProperty, size);
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            stack.AppendChild(text);
        }
        return new DataTemplate { VisualTree = stack };
    }

    private void BuildPanelActions()
    {
        HistoryActions.Children.Clear();
        Action(HistoryActions, L("reuse"), "reuse", () => WithHistory(e => RestoreHistory(e, false)));
        Action(HistoryActions, L("edit"), "edit", () => WithHistory(e => RestoreHistory(e, true)));
        Action(HistoryActions, "↶", "undo", () => ChangeHistory(session.Undo));
        Action(HistoryActions, "↷", "redo", () => ChangeHistory(session.Redo));

        var menu = new ContextMenu();
        Menu(menu, "reuse", () => WithHistory(e => RestoreHistory(e, false)));
        Menu(menu, "edit", () => WithHistory(e => RestoreHistory(e, true)));
        Menu(menu, "insertResult", () => WithHistory(e => Insert("(" + e.Result + ")")));
        Menu(menu, "copy", () => WithHistory(e => Copy(e.Result)));
        Menu(menu, "duplicate", () => WithHistory(e => ChangeHistory(() => session.Duplicate(e))));
        Menu(menu, "favorite", () => WithHistory(e => EditHistory(e with { Favorite = !e.Favorite })));
        Menu(menu, "pin", () => WithHistory(e => EditHistory(e with { Pinned = !e.Pinned })));
        Menu(menu, "note", () => WithHistory(WriteNote));
        menu.Items.Add(new Separator());
        Menu(menu, "delete", DeleteHistory);
        Menu(menu, "clearHistory", ClearHistory);
        menu.Items.Add(new Separator());
        Menu(menu, "import", ImportHistory);
        Menu(menu, "export", ExportHistory);
        HistoryList.ContextMenu = menu;
        var more = new Button { Content = "⋯", Style = (Style)FindResource("PlainButton") };
        NameControl(more, "history");
        HistoryActions.Children.Add(more);
        var actionsMenu = new ContextMenu();
        foreach (var item in menu.Items)
        {
            if (item is MenuItem action)
            {
                var clone = new MenuItem { Header = action.Header, Tag = action.Tag };
                clone.Click += (_, _) => ((Action)clone.Tag)();
                actionsMenu.Items.Add(clone);
            }
            else actionsMenu.Items.Add(new Separator());
        }
        more.ContextMenu = actionsMenu;
        more.Click += (_, _) =>
        {
            actionsMenu.PlacementTarget = more;
            actionsMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            actionsMenu.IsOpen = true;
        };

        MemoryBar.Children.Clear();
        clearMemoryButton = Action(MemoryBar, "MC", "mc", DeleteMemory);
        recallMemoryButton = Action(MemoryBar, "MR", "mr", RecallMemory);
        Action(MemoryBar, "M+", "mplus", () => StoreMemory('+'));
        Action(MemoryBar, "M−", "mminus", () => StoreMemory('-'));
        storeButton = Action(MemoryBar, "MS", "ms", () => StoreMemory('s'));
        MemoryActions.Children.Clear();
        Action(MemoryActions, L("recall"), "recall", RecallMemory);
        Action(MemoryActions, L("edit"), "editMemory", () => EditMemory(false));
        Action(MemoryActions, "+", "addMemory", () => EditMemory(true));
        Action(MemoryActions, "×", "delete", DeleteMemory);
    }

    private void Menu(ContextMenu menu, string key, Action callback)
    {
        var item = new MenuItem { Header = L(key), Tag = callback };
        item.Click += (_, _) => callback();
        menu.Items.Add(item);
    }

    private void HistoryFilterChanged(object sender, RoutedEventArgs e)
    {
        if (ready && !updating) RefreshHistory();
    }

    private void RefreshHistory()
    {
        if (!ready) return;
        var selected = HistoryList.SelectedItems.Cast<HistoryRow>().Select(r => r.Entry.Id).ToHashSet();
        var query = Search.Text.Trim();
        var filter = FilterPicker.SelectedIndex;
        var culture = CultureInfo.GetCultureInfo(session.Settings.Language == "fr" ? "fr-FR" : "en-US");
        var entries = session.History.Where(h => filter switch
        {
            1 => h.Favorite, 2 => h.Pinned, >= 3 and <= 5 => h.Mode == (CalculatorMode)(filter - 3), _ => true
        }).Where(h => query.Length == 0 || h.Expression.Contains(query, StringComparison.OrdinalIgnoreCase)
            || h.Result.Contains(query, StringComparison.OrdinalIgnoreCase) || h.Note.Contains(query, StringComparison.OrdinalIgnoreCase));
        var pinned = entries.OrderByDescending(h => h.Pinned);
        var ordered = SortPicker.SelectedIndex == 1 ? pinned.ThenBy(h => h.Created) : pinned.ThenByDescending(h => h.Created);
        var rows = ordered.Select(h => new HistoryRow(h, string.Join(" · ", new[]
        {
            h.Created.ToLocalTime().ToString("g", culture), L(h.Mode.ToString().ToLowerInvariant()),
            h.Favorite ? L("favorite") : "", h.Pinned ? L("pinned") : "", h.Note
        }.Where(s => s.Length > 0)))).ToList();
        HistoryHeading.Text = rows.Count == 0 ? L("noHistory") : L("history") + "  ·  " + rows.Count.ToString(culture);
        HistoryList.ItemsSource = rows;
        foreach (var row in rows.Where(row => selected.Contains(row.Entry.Id))) HistoryList.SelectedItems.Add(row);
        UpdateHistoryCommands();
    }

    private void HistorySelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateHistoryCommands();

    private void UpdateHistoryCommands()
    {
        if (HistoryActions.Children.Count < 4) return;
        ((Button)HistoryActions.Children[0]).IsEnabled = HistoryList.SelectedItem is HistoryRow;
        ((Button)HistoryActions.Children[1]).IsEnabled = HistoryList.SelectedItem is HistoryRow && session.Settings.SaveHistory;
        ((Button)HistoryActions.Children[2]).IsEnabled = session.CanUndo;
        ((Button)HistoryActions.Children[3]).IsEnabled = session.CanRedo;
    }

    private void WithHistory(Action<HistoryEntry> action)
    {
        if (HistoryList.SelectedItem is HistoryRow row) action(row.Entry);
    }

    private void HistoryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(HistoryList, e.OriginalSource as DependencyObject) is ListBoxItem item
            && item.Content is HistoryRow row) RestoreHistory(row.Entry, false);
    }

    private void HistoryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Delete) DeleteHistory();
        else if (e.Key == System.Windows.Input.Key.Enter) WithHistory(entry => RestoreHistory(entry, false));
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == System.Windows.Input.Key.Z) ChangeHistory(session.Undo);
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == System.Windows.Input.Key.Y) ChangeHistory(session.Redo);
        else return;
        e.Handled = true;
    }

    private void RestoreHistory(HistoryEntry entry, bool edit)
    {
        if (edit && !session.Settings.SaveHistory) { Notify("historyOff", true); return; }
        ChangeMode(entry.Mode, true);
        session.Settings = session.Settings with { Angle = entry.Settings.Angle, Precision = entry.Settings.Precision };
        updating = true;
        AnglePicker.SelectedIndex = (int)entry.Settings.Angle;
        updating = false;
        editing = edit ? entry : null;
        editingSeed = entry.Settings.RandomSeed;
        SetExpression(entry.Expression);
        if (edit)
        {
            var outcome = Calculator.Evaluate(entry.Expression, entry.Settings);
            preview.Stop();
            Result.Text = outcome.Value ?? "—";
            Notify(outcome.Success ? "preview" : outcome.Error ?? "loadError", !outcome.Success);
        }
        else
        {
            preview.Stop();
            var outcome = Calculator.Evaluate(entry.Expression, entry.Settings);
            committed = true;
            Result.Text = entry.Result;
            lastValue = outcome.Value == entry.Result ? outcome.RawValue : entry.Result;
            repeat = outcome.Value == entry.Result ? outcome.RepeatSuffix : null;
            Status.Text = "";
        }
        ScheduleSave();
    }

    private void ChangeHistory(Action edit)
    {
        try
        {
            edit();
            RefreshHistory();
            ScheduleSave();
        }
        catch (InvalidOperationException) { Notify("historyFull", true); }
    }

    private void EditHistory(HistoryEntry entry)
    {
        var now = DateTimeOffset.UtcNow;
        ChangeHistory(() => session.Edit(entry with { Updated = now < entry.Created ? entry.Created : now }));
    }

    private void WriteNote(HistoryEntry entry)
    {
        var values = Ask("note", (L("note"), entry.Note, 4096, true));
        if (values is not null) EditHistory(entry with { Note = values[0] });
    }

    private void DeleteHistory()
    {
        var ids = HistoryList.SelectedItems.Cast<HistoryRow>().Select(r => r.Entry.Id).ToHashSet();
        if (ids.Count == 0) return;
        if (editing is not null && ids.Contains(editing.Id)) editing = null;
        ChangeHistory(() => session.Remove(ids));
    }

    private void ClearHistory()
    {
        if (session.History.Count == 0 || MessageBox.Show(this, L("confirmClear"), L("history"),
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        editing = null;
        ChangeHistory(() => session.Remove(session.History.Select(h => h.Id).ToHashSet()));
    }

    private void ImportHistory()
    {
        if (!session.Settings.SaveHistory) { Notify("historyOff", true); return; }
        OpenJson(path => ChangeHistory(() => session.Import(WorkspaceFiles.ImportHistory(path))));
    }

    private void ExportHistory()
    {
        SaveDialog("JSON|*.json|CSV|*.csv|TXT|*.txt", "qaltiq-history", path =>
        {
            var selected = HistoryList.SelectedItems.Cast<HistoryRow>().Select(h => h.Entry).ToArray();
            WorkspaceFiles.ExportHistory(path, selected.Length > 1 ? selected : session.History);
        });
    }

    private void Copy(string value)
    {
        try { Clipboard.SetText(value); }
        catch (ExternalException) { Notify("clipboardError", true); }
    }

    private void RefreshMemory()
    {
        var requested = memoryId;
        MemoryList.ItemsSource = session.Memory.Select(m => new MemoryRow(m)).ToList();
        MemoryList.SelectedItem = MemoryList.Items.Cast<MemoryRow>().FirstOrDefault(m => m.Entry.Id == requested)
            ?? MemoryList.Items.Cast<MemoryRow>().FirstOrDefault();
        memoryId = (MemoryList.SelectedItem as MemoryRow)?.Entry.Id;
        UpdateMemoryCommands();
    }

    private void MemorySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        memoryId = (MemoryList.SelectedItem as MemoryRow)?.Entry.Id;
        UpdateMemoryCommands();
    }

    private void UpdateMemoryCommands()
    {
        if (clearMemoryButton is not null) clearMemoryButton.IsEnabled = memoryId.HasValue;
        if (recallMemoryButton is not null) recallMemoryButton.IsEnabled = memoryId.HasValue;
        if (storeButton is not null) storeButton.IsEnabled = memoryId.HasValue || session.Memory.Count < WorkspaceFiles.MemoryLimit;
    }

    private void RecallMemory()
    {
        if (session.Memory.Find(m => m.Id == memoryId) is not { } entry) return;
        if (committed) SetExpression("");
        Insert("(" + entry.Value + ")");
    }

    private void MemoryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(MemoryList, e.OriginalSource as DependencyObject) is ListBoxItem)
            RecallMemory();
    }

    private void StoreMemory(char op)
    {
        var value = lastValue;
        if (value is null && Expression.Text.Trim().Length != 0)
        {
            if (RandomCall.IsMatch(Expression.Text)) { Notify("randPreview"); return; }
            var result = Calculator.Evaluate(Expression.Text, Options());
            if (!result.Success) { Notify(result.Error ?? "syntax", true); return; }
            value = result.RawValue;
        }
        if (!session.StoreMemory(memoryId, value ?? "0", op)) { Notify("memoryFull", true); return; }
        if (memoryId is null) memoryId = session.Memory[^1].Id;
        RefreshMemory();
        ScheduleSave();
    }

    private void DeleteMemory()
    {
        if (memoryId is null) return;
        session.Memory.RemoveAll(m => m.Id == memoryId);
        RefreshMemory();
        ScheduleSave();
    }

    private void EditMemory(bool add)
    {
        var entry = add ? null : session.Memory.Find(m => m.Id == memoryId);
        if (!add && entry is null) return;
        var values = Ask("editMemory", (L("nameMemory"), entry?.Name ?? $"M {session.Memory.Count + 1}", 80, false),
            (L("value"), entry?.Value ?? lastValue ?? "0", Calculator.MaxExpressionLength, false));
        if (values is null) return;
        if (values[0].Trim().Length == 0) { Notify("syntax", true); return; }
        var result = Calculator.Evaluate(values[1], Options());
        if (result.RawValue is not { } value) { Notify(result.Error ?? "syntax", true); return; }
        if (!session.StoreMemory(entry?.Id, value, 's')) { Notify("memoryFull", true); return; }
        var index = entry is null ? session.Memory.Count - 1 : session.Memory.FindIndex(m => m.Id == entry.Id);
        var updated = session.Memory[index] with { Name = values[0].Trim() };
        session.Memory[index] = updated;
        memoryId = updated.Id;
        RefreshMemory();
        ScheduleSave();
    }

    private string[]? Ask(string title, params (string Label, string Text, int Limit, bool Multiline)[] fields)
    {
        var dialog = CreateDialog(L(title), 430);
        dialog.SizeToContent = SizeToContent.Height;
        var body = new StackPanel { Margin = new Thickness(18) };
        dialog.Content = body;
        var inputs = new List<TextBox>();
        foreach (var field in fields)
        {
            var input = new TextBox { Text = field.Text, MaxLength = field.Limit, AcceptsReturn = field.Multiline,
                TextWrapping = field.Multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalScrollBarVisibility = field.Multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
                MinHeight = field.Multiline ? 90 : 32, MaxHeight = field.Multiline ? 200 : 32 };
            body.Children.Add(new Label { Content = field.Label, Target = input });
            AutomationProperties.SetName(input, field.Label);
            body.Children.Add(input);
            inputs.Add(input);
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0) };
        body.Children.Add(buttons);
        Action(buttons, L("cancel"), "cancel", () => dialog.DialogResult = false).IsCancel = true;
        Action(buttons, L("ok"), "ok", () => dialog.DialogResult = true, false).IsDefault = true;
        dialog.Loaded += (_, _) => { inputs[0].Focus(); inputs[0].SelectAll(); };
        return dialog.ShowDialog() == true ? inputs.Select(i => i.Text).ToArray() : null;
    }

    private void OpenJson(Action<string> open, Window? owner = null)
    {
        var dialog = new OpenFileDialog { Filter = "JSON|*.json", CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog(owner ?? this) == true) FileAction(() => open(dialog.FileName), owner);
    }

    private void SaveDialog(string filter, string filename, Action<string> save, Window? owner = null)
    {
        var dialog = new SaveFileDialog { Filter = filter, FileName = filename, AddExtension = true };
        if (dialog.ShowDialog(owner ?? this) == true) FileAction(() => save(dialog.FileName), owner);
    }

    private void FileAction(Action action, Window? owner)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            var key = ex.Message == "historyFull" ? "historyFull" : "fileError";
            if (owner is null) Notify(key, true);
            else MessageBox.Show(owner, L(key), "Qaltiq", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
