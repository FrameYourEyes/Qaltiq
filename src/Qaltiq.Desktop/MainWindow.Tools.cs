using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Qaltiq.Core;

namespace Qaltiq.Desktop;

public partial class MainWindow
{
    private readonly Dictionary<CalculatorMode, FrameworkElement> tools = [];
    private CultureInfo DisplayCulture => CultureInfo.GetCultureInfo(session.Settings.Language == "fr" ? "fr-FR" : "en-US");

    private void ShowTool(bool reset = false)
    {
        if (reset) tools.Clear();
        var mode = session.Settings.Mode;
        if (mode <= CalculatorMode.Combined)
        {
            ToolsHost.Content = null;
            return;
        }
        if (!tools.TryGetValue(mode, out var view))
        {
            view = mode switch
            {
                CalculatorMode.Programmer => CreateProgrammer(),
                CalculatorMode.Graph => CreateGraph(),
                CalculatorMode.Converter => CreateConverter(),
                CalculatorMode.Dates => CreateDates(),
                _ => throw new InvalidOperationException()
            };
            tools[mode] = view;
        }
        ToolsHost.Content = view;
    }

    private static StackPanel ToolBody(out ScrollViewer view)
    {
        var body = new StackPanel { Margin = new Thickness(12, 8, 12, 12) };
        view = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        return body;
    }

    private T Field<T>(Panel parent, string label, T element) where T : FrameworkElement
    {
        parent.Children.Add(new Label { Content = label });
        parent.Children.Add(element);
        element.Margin = new Thickness(0, 0, 0, 6);
        AutomationProperties.SetName(element, label);
        return element;
    }

    private ComboBox ToolPicker(Panel parent, string label, System.Collections.IEnumerable items, int selection = 0)
    {
        var picker = new ComboBox { ItemsSource = items, SelectedIndex = selection, MinHeight = 29 };
        return Field(parent, label, picker);
    }

    private TextBox ToolResult(Panel parent, string label, int size = 23) => Field(parent, label, new TextBox
    {
        IsReadOnly = true, FontSize = size, MinHeight = 30, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Center
    });

    private TextBlock ToolStatus(Panel parent)
    {
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 3) };
        status.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        parent.Children.Add(status);
        return status;
    }

    private FrameworkElement CreateProgrammer()
    {
        var body = ToolBody(out var view);
        NumericBase[] bases = [NumericBase.Hex, NumericBase.Decimal, NumericBase.Octal, NumericBase.Binary];
        string[] labels = ["HEX", "DEC", "OCT", "BIN"];
        int[] widths = [8, 16, 32, 64];
        var options = TwoColumns(body);
        var radix = ToolPicker(Cell(options), L("base"), labels, 1);
        var width = ToolPicker(Cell(options), L("wordSize"), widths, 2);
        var signed = new CheckBox { Content = L("signed") };
        body.Children.Add(signed);

        var input = Field(body, L("value"), new TextBox { Text = "0", MaxLength = 66, MinHeight = 32 });
        var outputRow = TwoColumns(body);
        var outputs = labels.Select(label => ToolResult(Cell(outputRow), label, 15)).ToArray();
        var bits = new UniformGrid { Columns = 8, Margin = new Thickness(0, 4, 0, 5) };
        body.Children.Add(new Label { Content = L("bits") });
        body.Children.Add(bits);

        var operations = Enum.GetValues<BitOperation>();
        var operation = ToolPicker(body, L("operation"), new[] { "AND", "OR", "XOR", "NAND", "NOR", "NOT", "«", "»" });
        var operand = Field(body, L("operand"), new TextBox { Text = "0", MaxLength = 66 });
        var status = ToolStatus(body);
        var activeRadix = NumericBase.Decimal;
        var activeWidth = 32;
        var changing = false;
        int WidthOfWord() => widths[Math.Max(0, width.SelectedIndex)];
        NumericBase BaseOfWord() => bases[Math.Max(0, radix.SelectedIndex)];
        bool Signed() => signed.IsChecked == true;

        void Present()
        {
            if (changing) return;
            activeRadix = BaseOfWord();
            activeWidth = WidthOfWord();
            bits.Children.Clear();
            try
            {
                var value = Programmer.Parse(input.Text, activeRadix, activeWidth, Signed());
                for (var i = 0; i < outputs.Length; i++)
                    outputs[i].Text = Programmer.Format(value, bases[i], activeWidth, Signed());
                for (var i = activeWidth - 1; i >= 0; i--)
                {
                    var bit = i;
                    var bitLabel = $"{L("bit")} {bit}";
                    var on = (value & (1UL << bit)) != 0;
                    var button = new Button { Content = on ? "1" : "0", FontSize = 13, MinHeight = 29 };
                    AutomationProperties.SetName(button, $"{bitLabel} · {(on ? 1 : 0)}");
                    button.ToolTip = bitLabel;
                    if (on) button.SetResourceReference(ForegroundProperty, "Accent");
                    button.Click += (_, _) =>
                    {
                        input.Text = Programmer.Format(value ^ (1UL << bit), activeRadix, activeWidth, Signed());
                        if (bits.Children.Count > activeWidth - 1 - bit)
                            ((Button)bits.Children[activeWidth - 1 - bit]).Focus();
                    };
                    bits.Children.Add(button);
                }
                status.Text = "";
            }
            catch (Exception ex) when (ex is OverflowException or FormatException)
            {
                foreach (var output in outputs) output.Text = "";
                status.Text = L(ex is OverflowException ? "range" : "syntax");
            }
        }

        radix.SelectionChanged += (_, _) =>
        {
            changing = true;
            try
            {
                var raw = Programmer.Parse(input.Text, activeRadix, activeWidth, Signed());
                input.Text = Programmer.Format(raw, BaseOfWord(), WidthOfWord(), Signed());
            }
            catch (Exception ex) when (ex is OverflowException or FormatException) { }
            finally { changing = false; }
            Present();
        };
        width.SelectionChanged += (_, _) => Present();
        signed.Checked += (_, _) => Present();
        signed.Unchecked += (_, _) => Present();
        input.TextChanged += (_, _) => Present();
        operation.SelectionChanged += (_, _) =>
        {
            var selected = operations[Math.Max(0, operation.SelectedIndex)];
            operand.IsEnabled = selected != BitOperation.Not;
            NameControl(operand, selected is BitOperation.Left or BitOperation.Right ? "shiftCount" : "operand");
        };
        var actions = new WrapPanel();
        body.Children.Add(actions);
        Action(actions, L("equals"), "equals", () =>
        {
            try
            {
                var op = operations[operation.SelectedIndex];
                var value = Programmer.Parse(input.Text, activeRadix, activeWidth, Signed());
                var rhs = op switch
                {
                    BitOperation.Not => 0UL,
                    BitOperation.Left or BitOperation.Right => Programmer.Parse(operand.Text, NumericBase.Decimal, 64, false),
                    _ => Programmer.Parse(operand.Text, activeRadix, activeWidth, Signed())
                };
                input.Text = Programmer.Format(Programmer.Apply(op, value, rhs, activeWidth, Signed()), activeRadix, activeWidth, Signed());
                Present();
            }
            catch (Exception ex) when (ex is OverflowException or FormatException)
            {
                status.Text = L(ex is OverflowException ? "range" : "syntax");
            }
        }, false);
        Present();
        return view;
    }

    private FrameworkElement CreateConverter()
    {
        var body = ToolBody(out var view);
        var input = Field(body, L("value"), new TextBox { Text = "1", MaxLength = 64, MinHeight = 32 });
        var search = Field(body, L("searchUnits"), new TextBox { MaxLength = 60 });
        var category = ToolPicker(body, L("category"), Array.Empty<string>());
        var pairRow = TwoColumns(body);
        var from = ToolPicker(Cell(pairRow), L("from"), Array.Empty<string>());
        var to = ToolPicker(Cell(pairRow), L("to"), Array.Empty<string>());
        var precision = ToolPicker(body, L("decimalPlaces"), Enumerable.Range(0, 21), 10);
        var output = ToolResult(body, L("result"));
        var status = ToolStatus(body);
        var actions = new WrapPanel();
        body.Children.Add(actions);
        var favorite = ToolPicker(body, L("favorites"), Array.Empty<string>(), -1);
        var recent = ToolPicker(body, L("history"), Array.Empty<string>(), -1);
        var visible = Conversions.Categories.ToArray();
        ConversionEntry? current = null;
        var loading = false;
        var historyButton = new Button();

        void RefreshLists()
        {
            var old = loading;
            loading = true;
            favorite.ItemsSource = session.ConversionFavorites.Select(p => $"{L(p.Category)} · {p.From} → {p.To}").ToArray();
            recent.ItemsSource = session.ConversionHistory.Select(e => $"{e.Value.ToString("G8", DisplayCulture)} {e.Pair.From} → {e.Pair.To}").ToArray();
            loading = old;
        }

        void CalculateConversion()
        {
            if (loading) return;
            current = null;
            output.Clear();
            status.Text = "";
            historyButton.IsEnabled = false;
            if (category.SelectedIndex < 0 || from.SelectedItem is not Unit a || to.SelectedItem is not Unit b) return;
            if (!decimal.TryParse(input.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var amount))
            {
                if (input.Text.Length > 0) status.Text = L("syntax");
                return;
            }
            try
            {
                var unitCategory = visible[category.SelectedIndex];
                var result = Conversions.Convert(amount, unitCategory, a, b);
                current = new(new(unitCategory.Id, a.Symbol, b.Symbol), amount, result, DateTimeOffset.UtcNow);
                output.Text = $"{decimal.Round(result, Math.Max(0, precision.SelectedIndex)).ToString("G29", DisplayCulture)} {b.Symbol}";
                historyButton.IsEnabled = session.Settings.SaveHistory;
            }
            catch (ArithmeticException ex) { status.Text = L(ex is OverflowException ? "range" : ex.Message); }
        }

        void SelectUnits(int first, int second)
        {
            if (category.SelectedIndex < 0)
            {
                from.ItemsSource = to.ItemsSource = null;
                return;
            }
            var units = visible[category.SelectedIndex].Units;
            from.ItemsSource = to.ItemsSource = units;
            from.DisplayMemberPath = to.DisplayMemberPath = nameof(Unit.Symbol);
            from.SelectedIndex = first;
            to.SelectedIndex = second;
        }

        void Filter()
        {
            loading = true;
            var query = search.Text.Trim();
            visible = Conversions.Categories.Where(c => L(c.Id).Contains(query, StringComparison.OrdinalIgnoreCase)
                || c.Units.Any(u => u.Symbol.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
            category.ItemsSource = visible.Select(c => L(c.Id)).ToArray();
            category.SelectedIndex = visible.Length > 0 ? 0 : -1;
            SelectUnits(0, 1);
            loading = false;
            CalculateConversion();
        }

        void Restore(ConversionPair pair, decimal? amount = null)
        {
            loading = true;
            search.Clear();
            visible = Conversions.Categories.ToArray();
            category.ItemsSource = visible.Select(c => L(c.Id)).ToArray();
            category.SelectedIndex = Array.FindIndex(visible, c => c.Id == pair.Category);
            var units = visible[category.SelectedIndex].Units.ToList();
            SelectUnits(units.FindIndex(u => u.Symbol == pair.From), units.FindIndex(u => u.Symbol == pair.To));
            if (amount.HasValue) input.Text = amount.Value.ToString("G29", DisplayCulture);
            loading = false;
            CalculateConversion();
        }

        input.TextChanged += (_, _) => CalculateConversion();
        search.TextChanged += (_, _) => { if (!loading) Filter(); };
        category.SelectionChanged += (_, _) =>
        {
            if (loading) return;
            loading = true; SelectUnits(0, 1); loading = false; CalculateConversion();
        };
        from.SelectionChanged += (_, _) => CalculateConversion();
        to.SelectionChanged += (_, _) => CalculateConversion();
        precision.SelectionChanged += (_, _) => CalculateConversion();
        favorite.SelectionChanged += (_, _) =>
        {
            if (!loading && favorite.SelectedIndex >= 0) Restore(session.ConversionFavorites[favorite.SelectedIndex]);
        };
        recent.SelectionChanged += (_, _) =>
        {
            if (!loading && recent.SelectedIndex >= 0)
            {
                var entry = session.ConversionHistory[recent.SelectedIndex];
                Restore(entry.Pair, entry.Value);
            }
        };
        Action(actions, L("swap"), "swap", () =>
        {
            if (category.SelectedIndex < 0) return;
            loading = true;
            (from.SelectedIndex, to.SelectedIndex) = (to.SelectedIndex, from.SelectedIndex);
            loading = false;
            CalculateConversion();
        }, false);
        Action(actions, L("favorite"), "favorite", () =>
        {
            if (current is not { Pair: var pair }) return;
            if (!session.ConversionFavorites.Remove(pair))
            {
                if (session.ConversionFavorites.Count >= 100) { status.Text = L("limit"); return; }
                session.ConversionFavorites.Add(pair);
            }
            RefreshLists();
            ScheduleSave();
        });
        historyButton = Action(actions, L("saveConversion"), "saveConversion", () =>
        {
            if (current is null || !session.Settings.SaveHistory) return;
            session.ConversionHistory.Insert(0, current with { Created = DateTimeOffset.UtcNow });
            if (session.ConversionHistory.Count > 200) session.ConversionHistory.RemoveAt(200);
            RefreshLists();
            ScheduleSave();
            status.Text = L("saved");
        });
        Action(actions, L("clearHistory"), "clearHistory", () =>
        {
            if (session.ConversionHistory.Count == 0 || MessageBox.Show(this, L("confirmClear"), L("converter"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            session.ConversionHistory.Clear();
            RefreshLists();
            ScheduleSave();
        });
        RefreshLists();
        Filter();
        return view;
    }

    private FrameworkElement CreateDates()
    {
        var body = ToolBody(out var view);
        var now = DateTime.Today;
        var mode = ToolPicker(body, L("operation"), new[] { L("difference"), L("age"), L("shiftDate") });
        var start = Field(body, L("startDate"), new DatePicker { SelectedDate = now, MinHeight = 30 });
        var startLabel = body.Children.OfType<Label>().Last();
        var second = new StackPanel();
        body.Children.Add(second);
        var end = Field(second, L("endDate"), new DatePicker { SelectedDate = now, MinHeight = 30 });
        var shift = new StackPanel();
        body.Children.Add(shift);
        var offset = Field(shift, L("offset"), new TextBox { Text = "1", MaxLength = 12 });
        var units = ToolPicker(shift, L("timeUnit"), new[] { L("days"), L("weeks"), L("months"), L("years") });
        var output = ToolResult(body, L("result"));
        var status = ToolStatus(body);

        void Refresh()
        {
            var action = mode.SelectedIndex;
            second.Visibility = action == 2 ? Visibility.Collapsed : Visibility.Visible;
            shift.Visibility = action == 2 ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(start, L(action == 1 ? "birthDate" : "startDate"));
            startLabel.Content = L(action == 1 ? "birthDate" : "startDate");
            output.Clear();
            status.Text = "";
            if (start.SelectedDate is not { } a) return;
            var first = DateOnly.FromDateTime(a);
            try
            {
                if (action == 2)
                {
                    if (!int.TryParse(offset.Text, NumberStyles.Integer, DisplayCulture, out var count))
                    {
                        if (offset.Text.Length > 0) status.Text = L("syntax");
                        return;
                    }
                    output.Text = DateMath.Shift(first, count, (CalendarUnit)units.SelectedIndex).ToString("D", DisplayCulture);
                }
                else if (end.SelectedDate is { } b)
                {
                    if (action == 1 && a > b) { status.Text = L("domain"); return; }
                    var result = DateMath.Between(first, DateOnly.FromDateTime(b));
                    output.Text = $"{result.Years} {L("years")} · {result.Months} {L("months")} · {result.Days} {L("days")}\n"
                        + $"{result.TotalDays:N0} {L("totalDays")}";
                }
            }
            catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException) { status.Text = L("range"); }
        }

        mode.SelectionChanged += (_, _) => Refresh();
        start.SelectedDateChanged += (_, _) => Refresh();
        end.SelectedDateChanged += (_, _) => Refresh();
        start.DateValidationError += (_, _) => { status.Text = L("syntax"); output.Clear(); };
        end.DateValidationError += (_, _) => { status.Text = L("syntax"); output.Clear(); };
        offset.TextChanged += (_, _) => Refresh();
        units.SelectionChanged += (_, _) => Refresh();
        Refresh();
        return view;
    }

    private static UniformGrid TwoColumns(Panel parent)
    {
        var grid = new UniformGrid { Columns = 2, Margin = new Thickness(-3, 0, -3, 0) };
        parent.Children.Add(grid);
        return grid;
    }

    private static StackPanel Cell(Panel parent)
    {
        var cell = new StackPanel { Margin = new Thickness(3, 0, 3, 0) };
        parent.Children.Add(cell);
        return cell;
    }
}
