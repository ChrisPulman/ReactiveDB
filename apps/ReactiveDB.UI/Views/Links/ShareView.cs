// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Links;

namespace ReactiveDB.UI.Views.Links;

/// <summary>Shows a shared database: its state, and below it the operations, clients, activity and certificates.</summary>
internal sealed class ShareView : UserControl, IDisposable
{
    /// <summary>Position of the operations.</summary>
    internal const int OperationsTab = 0;

    /// <summary>Position of the clients.</summary>
    internal const int ClientsTab = 1;

    /// <summary>Position of the activity.</summary>
    internal const int ActivityTab = 2;

    /// <summary>Text size of the switch.</summary>
    private const double TabSize = 13;

    /// <summary>Height of the switch.</summary>
    private const double TabHeight = 30;

    /// <summary>Height below which the section scrolls.</summary>
    private const double MinimumHeight = 400;

    /// <summary>Column with a fingerprint.</summary>
    private const string FingerprintColumn = "Fingerprint";

    /// <summary>Column that tells whether an entry can be used.</summary>
    private const string StateColumn = "State";

    /// <summary>Column with the end of a validity.</summary>
    private const string UntilColumn = "Valid until";

    /// <summary>Space beside the names on the switch.</summary>
    private static readonly Thickness TabPadding = new(12, 4);

    /// <summary>State of the database.</summary>
    private readonly ShareHeader _header;

    /// <summary>Lists in the order of the switch.</summary>
    private readonly LinkTable[] _tables;

    /// <summary>Names of the lists.</summary>
    private readonly TabStrip _switch = new();

    /// <summary>Initializes a new instance of the <see cref="ShareView"/> class.</summary>
    /// <param name="header">State of the database.</param>
    /// <param name="tables">Lists in the order of the switch.</param>
    private ShareView(ShareHeader header, LinkTable[] tables)
    {
        _header = header;
        _tables = tables;
    }

    /// <summary>Gets the state of the database.</summary>
    internal ShareHeader Header => _header;

    /// <summary>Gets the switch between the lists.</summary>
    internal Control Switch => _switch;

    /// <summary>Gets the visible list.</summary>
    internal LinkTable Current => _tables[Math.Max(0, _switch.SelectedIndex)];

    /// <summary>Gets the row of the request that the user has chosen, or -1. The first row is selected in every list, so it counts only while the list has the keyboard.</summary>
    internal int ChosenCall
    {
        get
        {
            var activity = _tables[ActivityTab];
            return activity.Selected > 0 || FocusFinder.IsWithin(activity) ? activity.Selected : -1;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var table in _tables)
        {
            table.Dispose();
        }
    }

    /// <summary>Creates the view.</summary>
    /// <param name="header">State of the database.</param>
    /// <param name="actions">Actions of the operations, clients, activity and certificates.</param>
    /// <param name="report">Receives copy results.</param>
    /// <returns>The view.</returns>
    internal static ShareView Create(ShareHeader header, ShareActions actions, Action<string> report)
    {
        string[] titles = ["Operations", "Clients", "Activity", "Certificates"];
        var operations = LinkTable.Create(
            titles[0],
            "Nothing is shared yet. Add a query or command that clients can run.",
            ["Name", "Kind", "Description", StateColumn, "Row limit", "Time limit"],
            report,
            [.. actions.Operations]);
        var clients = LinkTable.Create(
            titles[1],
            "Nobody was invited yet. An invitation is one file that lets a person or program use the operations.",
            ["Name", "Can use", StateColumn, "Latest request", UntilColumn, "Invited", FingerprintColumn],
            report,
            [.. actions.Clients]);
        var activity = LinkTable.Create(
            titles[2],
            "No client has asked for anything since the application was started.",
            ["Time", "Client", "Operation", "Rows", "Duration", "Result", "Address"],
            report,
            [.. actions.Activity]);
        var certificates = LinkTable.Create(
            titles[3],
            "ReactiveDB creates the certificates when you share a database for the first time.",
            ["Certificate", "Name", StateColumn, UntilColumn, "Private key", FingerprintColumn],
            report,
            [.. actions.Certificates]);
        var view = new ShareView(header, [operations, clients, activity, certificates]);
        view.Content = view.CreateLayout(titles);
        return view;
    }

    /// <summary>Names a request.</summary>
    /// <param name="call">Request.</param>
    /// <returns>What was asked for, and by whom.</returns>
    internal static string Title(LinkCall call) => call.Operation.Length == 0 ? $"Connection of {call.Client}" : $"{call.Operation}, asked for by {call.Client}";

    /// <summary>Writes everything about a request, because the list shortens long results.</summary>
    /// <param name="call">Request.</param>
    /// <returns>The result, then the facts.</returns>
    internal static string Details(LinkCall call)
    {
        var length = call.Rows is { } rows ? StatusText.Rows(rows, call.Duration) : $"after {StatusText.Duration(call.Duration)}";
        return $"{call.Result}{Environment.NewLine}{Environment.NewLine}{Time(call.Time)}, {length}, from {call.Address}";
    }

    /// <summary>Shows one list.</summary>
    /// <param name="tab">Position on the switch.</param>
    internal void Go(int tab) => _switch.SelectedIndex = tab;

    /// <summary>Shows the facts.</summary>
    /// <param name="facts">Facts.</param>
    /// <param name="name">Database name.</param>
    /// <param name="calls">Latest requests, newest first.</param>
    /// <param name="added">Number of new requests before the selected one.</param>
    internal void Show(ShareFacts facts, string name, LinkCall[] calls, int added)
    {
        var now = TimeProvider.System.GetLocalNow();
        _header.Show(facts, name);
        _tables[OperationsTab].Show(Rows(facts.Definition.Operations, Row), true);
        _tables[ClientsTab].Show(Rows(facts.Definition.Clients, client => Row(client, facts, calls, now)), true);
        List<object?[]> certificates = [];
        Add(certificates, "Certificate authority", facts.Authority, now);
        Add(certificates, "This computer", facts.Server, now);
        _tables[^1].Show([.. certificates]);
        Show(calls, added);
    }

    /// <summary>Shows the latest requests.</summary>
    /// <param name="calls">Requests, newest first.</param>
    /// <param name="added">Number of new requests before the selected one.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Show(LinkCall[] calls, int added) => _tables[ActivityTab].Show(
        Array.ConvertAll<LinkCall, object?[]>(
            calls,
            static call => [Time(call.Time), call.Client, call.Operation, call.Rows is { } rows ? rows : string.Empty, StatusText.Duration(call.Duration), call.Result, call.Address]),
        added: added);

    /// <summary>Creates rows for a list.</summary>
    /// <typeparam name="T">Entry type.</typeparam>
    /// <param name="entries">Entries.</param>
    /// <param name="row">Creates one row.</param>
    /// <returns>Rows in the order of the entries.</returns>
    private static object?[][] Rows<T>(IReadOnlyList<T> entries, Func<T, object?[]> row)
    {
        var rows = new object?[entries.Count][];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = row(entries[index]);
        }

        return rows;
    }

    /// <summary>Creates the row of an operation.</summary>
    /// <param name="operation">Operation.</param>
    /// <returns>Values in column order.</returns>
    private static object?[] Row(SharedOperation operation) =>
    [
        operation.Name,
        operation.IsCommand ? "command" : "query",
        operation.Description,
        operation.IsEnabled ? "On" : "Off",
        operation.IsCommand ? string.Empty : operation.Rows,
        StatusText.Count(operation.Seconds, "second"),
    ];

    /// <summary>Creates the row of a client.</summary>
    /// <param name="client">Client.</param>
    /// <param name="facts">Facts with the connected clients.</param>
    /// <param name="calls">Latest requests.</param>
    /// <param name="now">Present time.</param>
    /// <returns>Values in column order.</returns>
    private static object?[] Row(SharedClient client, ShareFacts facts, LinkCall[] calls, DateTimeOffset now)
    {
        var latest = Array.Find(calls, call => call.Fingerprint == client.Fingerprint);
        return
        [
            client.Name,
            client.Allowed is { } allowed ? StatusText.Count(allowed.Count, "operation") : "Everything",
            facts.State(client, now),
            latest is null ? "Not since the start" : Moment(latest.Time, now),
            Day(client.Expires),
            Day(client.Added),
            LinkFingerprint.Grouped(client.Fingerprint),
        ];
    }

    /// <summary>Adds the row of a certificate that exists.</summary>
    /// <param name="rows">Receives the row.</param>
    /// <param name="purpose">Purpose of the certificate.</param>
    /// <param name="certificate">Facts, or null.</param>
    /// <param name="now">Present time.</param>
    private static void Add(List<object?[]> rows, string purpose, CertificateFacts? certificate, DateTimeOffset now)
    {
        if (certificate is null)
        {
            return;
        }

        rows.Add([
            purpose,
            certificate.Name,
            CertificateFacts.Validity(certificate.Expires, now),
            Day(certificate.Expires),
            certificate.HasKey ? "On this computer" : "Not here",
            LinkFingerprint.Grouped(certificate.Fingerprint)]);
    }

    /// <summary>Writes a time for people.</summary>
    /// <param name="time">Time.</param>
    /// <returns>Date and time without fractions.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Time(DateTimeOffset time) => time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>Writes the time of today, or an earlier day.</summary>
    /// <param name="time">Time.</param>
    /// <param name="now">Present time.</param>
    /// <returns>Short text.</returns>
    private static string Moment(DateTimeOffset time, DateTimeOffset now) => time.Date == now.Date ? time.ToString("'Today' HH:mm", CultureInfo.InvariantCulture) : Day(time);

    /// <summary>Writes a day for people.</summary>
    /// <param name="time">Time.</param>
    /// <returns>The date.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Day(DateTimeOffset time) => time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Creates the switch and the area of the lists.</summary>
    /// <param name="titles">Names on the switch.</param>
    /// <returns>The content.</returns>
    private ScrollViewer CreateLayout(string[] titles)
    {
        AutomationProperties.SetName(_switch, "Parts of the shared database");

        // The arrow keys move between the names, and the Tab key moves on to the buttons.
        KeyboardNavigation.SetTabNavigation(_switch, KeyboardNavigationMode.Once);
        foreach (var title in titles)
        {
            _ = _switch.Items.Add(new TabStripItem { Content = title, FontSize = TabSize, MinHeight = TabHeight, Padding = TabPadding });
        }

        var content = new Panel();
        content.Children.AddRange(_tables);
        _switch.SelectionChanged += (_, _) => ShowTab();
        _switch.SelectedIndex = 0;
        ShowTab();
        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(_header, Dock.Top));
        layout.Children.Add(Build.Docked(
            new ScrollViewer { Content = _switch, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled },
            Dock.Top));
        layout.Children.Add(content);

        // In a low window the whole section scrolls, because a list of one row could not be used.
        var scroller = new ScrollViewer { Content = layout };
        scroller.SizeChanged += (_, e) => layout.Height = Math.Max(MinimumHeight, e.NewSize.Height);
        return scroller;
    }

    /// <summary>Shows the selected list and hides the others.</summary>
    private void ShowTab()
    {
        for (var index = 0; index < _tables.Length; index++)
        {
            _tables[index].IsVisible = index == _switch.SelectedIndex;
        }
    }
}
