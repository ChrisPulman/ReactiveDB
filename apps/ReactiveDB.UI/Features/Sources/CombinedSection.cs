// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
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

    /// <summary>Virtualized list.</summary>
    private readonly ListBox _list = new() { BorderThickness = default, Background = Brushes.Transparent };

    /// <summary>Listed tables. A table that was only renamed is still the same one.</summary>
    private readonly EntryList<HubTable> _tables;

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
        _tables = EntryList<HubTable>.Create(_list, static table => (table.Source, table.Origin.Item), static () => { }, OnFilled);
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
        section._list.ItemTemplate = new FuncDataTemplate<HubTable>((table, _) => table is null ? new Panel() : CreateRow(hub, table));
        section._list.ContainerPrepared += (_, e) => section.SetName(e.Container, section._tables.Entries[e.Index]);
        section._list.DoubleTapped += (_, _) => section.Open();

        // The list would use the Enter key to select the current row again.
        section._list.AddHandler(InputElement.KeyDownEvent, (_, e) => e.Handled = e.Key is Key.Enter && section.Open(), RoutingStrategies.Tunnel);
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

    /// <summary>Names a row for assistive technology.</summary>
    /// <param name="container">Row.</param>
    /// <param name="table">Its table.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void SetName(Control container, HubTable table) => AutomationProperties.SetName(container, $"{table.Name}, {Describe(_hub, table)}");

    /// <summary>Lists the current tables with their row counts.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Refresh() => _tables.Fill(_hub.Tables);

    /// <summary>Selects the first table of a new list, and writes the row counts of the visible rows, because a row stays with its table.</summary>
    private void OnFilled()
    {
        if (_tables is { Chosen: null, IsLost: false, Entries.Count: > 0 })
        {
            _tables.Select(0);
        }

        foreach (var container in _list.GetRealizedContainers())
        {
            if (_list.ItemFromContainer(container) is not HubTable table)
            {
                continue;
            }

            SetName(container, table);
            if (container is ListBoxItem { Presenter.Child: StackPanel { Children: [.., TextBlock detail] } })
            {
                detail.Text = Describe(_hub, table);
            }
        }
    }
}
