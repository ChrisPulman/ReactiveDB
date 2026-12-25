// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.Data.Hub;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Lists the combined tables with their sources and the rows that queries have read.</summary>
internal sealed class CombinedSection : ISection
{
    /// <summary>Space around the content.</summary>
    private const double Edge = 12;

    /// <summary>Combined sources.</summary>
    private readonly HubSession _hub;

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Listed tables.</summary>
    private readonly AvaloniaList<HubTable> _tables = [];

    /// <summary>Virtualized list.</summary>
    private readonly ListBox _list = new() { BorderThickness = default, Background = Brushes.Transparent };

    /// <summary>Follows the queries.</summary>
    private readonly IDisposable _reads;

    /// <summary>Follows the selection and the copies in memory.</summary>
    private readonly IDisposable _updates;

    /// <summary>Initializes a new instance of the <see cref="CombinedSection"/> class.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <param name="shell">Application.</param>
    private CombinedSection(HubSession hub, AppShell shell)
    {
        _hub = hub;
        _shell = shell;
        View = new DockPanel { Margin = new(Edge), VerticalSpacing = Edge };
        _reads = hub.Reads.Subscribe(_ => Dispatcher.UIThread.Post(Refresh));
        _updates = hub.Updates.Subscribe(_ => Dispatcher.UIThread.Post(Refresh));
    }

    /// <inheritdoc/>
    public Control View { get; }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _reads.Dispose();
        _updates.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public void Focus()
    {
        if (_list.ContainerFromIndex(Math.Max(0, _list.SelectedIndex)) is not { } row || !row.Focus(NavigationMethod.Tab))
        {
            _ = _list.Focus(NavigationMethod.Tab);
        }
    }

    /// <inheritdoc/>
    public void Show(bool isVisible)
    {
        if (isVisible)
        {
            Refresh();
        }
    }

    /// <summary>Creates the section.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <param name="shell">Application.</param>
    /// <param name="change">Command that changes the selection.</param>
    /// <returns>The section.</returns>
    internal static CombinedSection Create(HubSession hub, AppShell shell, string change)
    {
        var section = new CombinedSection(hub, shell);
        AutomationProperties.SetName(section._list, "Combined tables");
        section._list.ItemsSource = section._tables;
        section._list.ItemTemplate = new FuncDataTemplate<HubTable>((table, _) => table is null ? new Panel() : CreateRow(hub, table));
        section._list.ContainerPrepared += (_, e) => AutomationProperties.SetName(e.Container, $"{section._tables[e.Index].Name}, {Describe(hub, section._tables[e.Index])}");
        section._list.DoubleTapped += (_, _) => section.Open();
        section._list.KeyDown += (_, e) => e.Handled = e.Key is Key.Enter && section.Open();
        var explanation = Build.Text("Write one query with any of these names. Rows stay in their sources, and a query reads only the columns and rows that it needs.", Palette.Muted);
        var button = Build.Action("Choose tables…", "Add, remove and rename the tables", () => _ = shell.Commands.RunAsync(shell.Commands.Find(change)!, new(shell, hub)));
        button.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        ((DockPanel)section.View).Children.AddRange([Build.Docked(explanation, Dock.Top), Build.Docked(button, Dock.Top), section._list]);
        return section;
    }

    /// <summary>Describes where the rows of a table are and how many of them were read.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <param name="table">Table.</param>
    /// <returns>One line.</returns>
    private static string Describe(HubSession hub, HubTable table)
    {
        var name = table.OriginName == table.Source.Name ? table.OriginName : $"{table.OriginName} in {table.Source.Name}";
        var origin = $"{name} ({table.Source.Adapter})";
        if (hub.IsLoaded(table))
        {
            return $"{origin}. Loaded into memory.";
        }

        if (table.Attachment is not null && table.TotalRows == 0)
        {
            return $"{origin}. Read directly from the open database.";
        }

        if (table.TotalRows == 0)
        {
            return $"{origin}. No rows read yet.";
        }

        return table.LatestRows == 0
            ? $"{origin}. Not read by the latest query, {StatusText.Rows(table.TotalRows)} in total."
            : $"{origin}. {StatusText.Rows(table.LatestRows)} read by the latest query, {table.TotalRows:N0} in total.";
    }

    /// <summary>Creates a row.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <param name="table">Table.</param>
    /// <returns>The row.</returns>
    private static StackPanel CreateRow(HubSession hub, HubTable table)
    {
        var name = Build.Text(table.Name);
        name.FontWeight = FontWeight.SemiBold;
        var row = new StackPanel();
        row.Children.AddRange([name, Build.Text(Describe(hub, table), Palette.Muted)]);
        return row;
    }

    /// <summary>Opens the selected table.</summary>
    /// <returns>Whether a table is selected.</returns>
    private bool Open()
    {
        if (_list.SelectedItem is not HubTable table)
        {
            return false;
        }

        _ = _shell.OpenAsync(_hub, table.Item);
        return true;
    }

    /// <summary>Lists the current tables with their row counts.</summary>
    private void Refresh()
    {
        var selected = _list.SelectedIndex;
        var hadFocus = _list.IsKeyboardFocusWithin;
        _tables.Clear();
        _tables.AddRange(_hub.Tables);
        _list.SelectedIndex = Math.Min(Math.Max(selected, 0), _tables.Count - 1);
        if (hadFocus)
        {
            Focus();
        }
    }
}
