// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Model;

/// <summary>Lets the user choose sample values for each column of a table, shows some rows and stores as many as wanted.</summary>
internal sealed class SampleForm : IDisposable
{
    /// <summary>Rows in the preview.</summary>
    private const int PreviewRows = 20;

    /// <summary>First suggestion for the number of rows.</summary>
    private const int UsualRows = 1000;

    /// <summary>Most rows of one run.</summary>
    private const long MaximumRows = 100_000_000;

    /// <summary>Height of the preview.</summary>
    private const double PreviewHeight = 220;

    /// <summary>Width of the number of rows.</summary>
    private const double CountWidth = 130;

    /// <summary>Space between two columns of the table.</summary>
    private const double LineGap = 4;

    /// <summary>Largest height of the list of columns, so that the preview stays near it.</summary>
    private const double ListHeight = 308;

    /// <summary>Widths of name, kind, setting and share.</summary>
    private const string LineColumns = "2*,176,3*,64";

    /// <summary>The filled table.</summary>
    private readonly SampleTable _table;

    /// <summary>Lines in the order of the columns.</summary>
    private readonly List<SampleLine> _lines = [];

    /// <summary>List that creates the controls of lines near the visible ones only, because a table can have a thousand columns. The Tab key reaches the next lines.</summary>
    private readonly ItemsControl _list = new() { ItemsPanel = new FuncTemplate<Panel?>(static () => new VirtualizingStackPanel { CacheLength = 1 }) };

    /// <summary>Number of rows.</summary>
    private readonly TextBox _count = new() { Text = UsualRows.ToString(CultureInfo.InvariantCulture), Width = CountWidth, HorizontalAlignment = HorizontalAlignment.Left };

    /// <summary>What must be corrected, or how the rows look.</summary>
    private readonly TextBlock _status = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Grid with the first rows.</summary>
    private readonly GridPanel _preview;

    /// <summary>Rows of the preview.</summary>
    private readonly RowList _rows = new();

    /// <summary>Tells whether the rows can be stored.</summary>
    private readonly StateSignal<bool> _ready = new(false);

    /// <summary>Selection of values.</summary>
    private int _selection = 1;

    /// <summary>Initializes a new instance of the <see cref="SampleForm"/> class.</summary>
    /// <param name="table">Table.</param>
    /// <param name="preview">Grid for the preview.</param>
    private SampleForm(SampleTable table, GridPanel preview) => (_table, _preview) = (table, preview);

    /// <inheritdoc/>
    public void Dispose()
    {
        _preview.Dispose();
        _rows.Dispose();
        _ready.Dispose();
    }

    /// <summary>Fills a table with sample data.</summary>
    /// <param name="target">Table.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var (shell, session, item) = (target.Shell, target.Source, target.Relation!);
        var (succeeded, table) = await shell.Work.RunAsync(
            new($"Reading {item.Name}"),
            (_, token) => SampleTable.ReadAsync(session, item, token));
        if (!succeeded || table is null)
        {
            return;
        }

        using var form = new SampleForm(table, GridPanel.Create(shell.Work.Report));
        long stored = 0;
        var options = new DialogOptions { IsWide = true, Ready = form._ready, Start = form.Start, Loss = WorkRequest.Repeat };
        var isDone = await shell.Dialogs.ShowAsync(
            $"Fill {item.Name} with sample data",
            form.CreateBody(),
            "Add rows",
            async (progress, token) =>
            {
                var (rows, count) = (form.Read(), form.Count());
                stored = await Task.Run(() => StoreAsync(session, item, rows, count, progress, token), token);
            },
            options);
        if (!isDone)
        {
            return;
        }

        await shell.RefreshAsync(session);
        if (shell.OpenTable(session, item, SectionIds.Data) is { Current: DataSection } page)
        {
            // The user can have gone on to another page, where the key would run a script.
            _ = page.HandleKey(Key.F5, KeyModifiers.None);
        }

        shell.Work.Report($"Added {StatusText.Rows(stored)} to {item.Name}");
    }

    /// <summary>Stores rows. A failure or cancellation stores none.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="rows">Rows.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="progress">Receives the number of stored rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Number of stored rows.</returns>
    internal static async Task<long> StoreAsync(IDataSession session, CatalogItem table, SampleRows rows, long count, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        var columns = SqlList.Map(rows.Columns, static column => column.Column);
        var request = new StoreRequest(table, StoreMode.Append, columns, []);
        return await session.StoreAsync(request, rows.Create(count, cancellationToken), new RowProgress(progress, count), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates the controls of a line.</summary>
    /// <param name="line">Line, or null while a container has none.</param>
    /// <returns>The controls.</returns>
    private static Panel CreateLine(SampleLine? line)
    {
        var view = line?.CreateView(LineColumns) ?? new Panel();
        view.Margin = new(0, 0, 0, LineGap);
        return view;
    }

    /// <summary>Moves the keyboard to the number of rows.</summary>
    private void Start()
    {
        _ = _count.Focus();
        _count.SelectAll();
    }

    /// <summary>Creates the content of the dialog.</summary>
    /// <returns>The content.</returns>
    private StackPanel CreateBody()
    {
        var titles = new Grid { ColumnDefinitions = new(LineColumns), ColumnSpacing = Build.Gap };
        string[] names = ["Column", "Values", "Setting", "Empty %"];
        for (var column = 0; column < names.Length; column++)
        {
            titles.Children.Add(Build.Placed(Build.Label(names[column], Palette.Muted), 0, column));
        }

        foreach (var column in _table.Columns)
        {
            _lines.Add(new(column, _lines.Count, Show));
        }

        // The scroll bar covers the end of the lines.
        titles.Margin = new(0, 0, Build.Gap, 0);
        _list.Margin = titles.Margin;
        _list.ItemsSource = _lines;
        _list.ItemTemplate = new FuncDataTemplate<SampleLine>(static (line, _) => CreateLine(line));

        KeyboardNavigation.SetTabNavigation(_list, KeyboardNavigationMode.Local);
        var lines = new StackPanel { Spacing = LineGap };
        lines.Children.AddRange([titles, new ScrollViewer { Content = _list, MaxHeight = ListHeight }]);
        _count.TextChanged += (_, _) => Show();
        AutomationProperties.SetName(_count, "Number of rows");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _preview.Height = PreviewHeight;
        _preview.Grid.Show(_rows);
        var other = Build.Action("Other values", "Show another selection of values", () =>
        {
            _selection++;
            Show();
        });
        var top = Build.Row(Build.Field("Number of rows", _count), other);
        other.VerticalAlignment = VerticalAlignment.Bottom;
        var body = new StackPanel { Spacing = Build.Gap };
        body.Children.AddRange([top, lines, _status, _preview]);
        Show();
        return body;
    }

    /// <summary>Reads the number of rows.</summary>
    /// <returns>The number.</returns>
    /// <exception cref="InputException">The text is not a valid number.</exception>
    private long Count() =>
        long.TryParse(_count.Text?.Trim(), NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out var count) && count is > 0 and <= MaximumRows
            ? count
            : throw new InputException($"Enter a number of rows from 1 to {MaximumRows:N0}.");

    /// <summary>Reads the rules.</summary>
    /// <returns>Rows for the table.</returns>
    /// <exception cref="InputException">A rule is wrong.</exception>
    private SampleRows Read() => new(_table, _lines.ConvertAll(static line => line.Read()), _selection);

    /// <summary>Shows the first rows, or what must be corrected.</summary>
    private void Show()
    {
        try
        {
            var rows = Read();
            var count = Count();
            rows.Require(count);
            var names = SqlList.Map(rows.Columns, static column => column.Column.Name);
            object?[][] values = [.. rows.Create(Math.Min(count, PreviewRows))];
            _rows.Replace(names, values);
            _status.Text = values.Length == 1 ? "The row" : $"The first {values.Length:N0} rows";
            _ready.Value = true;
        }
        catch (InputException error)
        {
            _status.Text = error.Message;
            _ready.Value = false;
        }

        _ = Build.Paint(_status, TextBlock.ForegroundProperty, _ready.Value ? Palette.Muted : Palette.Danger);
    }
}
