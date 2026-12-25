// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Asks for the two sides of a comparison and suggests the key and the columns.</summary>
internal sealed class CompareSetup : IAsyncDisposable
{
    /// <summary>First part of the field names of the left side.</summary>
    private const string LeftSide = "Left";

    /// <summary>First part of the field names of the right side.</summary>
    private const string RightSide = "Right";

    /// <summary>Last part of the name of a source field.</summary>
    private const string Source = "-source";

    /// <summary>Last part of the name of a file field.</summary>
    private const string FilePath = "-file";

    /// <summary>Last part of the name of a table field.</summary>
    private const string Table = "-table";

    /// <summary>Last part of the name of a version field.</summary>
    private const string Version = "-version";

    /// <summary>Field with the key.</summary>
    private const string Key = "key";

    /// <summary>Field with the compared columns.</summary>
    private const string Columns = "columns";

    /// <summary>Value of the source field that asks for a file.</summary>
    private const string OtherFile = "file";

    /// <summary>Application with the open sources.</summary>
    private readonly AppShell _shell;

    /// <summary>Files that this form opened and that nobody else closes.</summary>
    private readonly List<IDataSession> _files = [];

    /// <summary>Lets one field at a time open a file.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Comparison whose settings change, or null for a new one.</summary>
    private readonly ComparePlan? _current;

    /// <summary>What the user chose, or null.</summary>
    private ComparePlan? _plan;

    /// <summary>Initializes a new instance of the <see cref="CompareSetup"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="current">Comparison whose settings change, or null.</param>
    private CompareSetup(AppShell shell, ComparePlan? current)
    {
        _shell = shell;
        _current = current;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        foreach (var session in _files)
        {
            await session.DisposeAsync();
        }

        _gate.Dispose();
    }

    /// <summary>Shows the form.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="left">Suggested first side, or null.</param>
    /// <param name="right">Suggested second side, or null.</param>
    /// <param name="current">Comparison whose settings change, or null.</param>
    /// <returns>What to compare, or null when the user canceled.</returns>
    internal static async Task<ComparePlan?> AskAsync(AppShell shell, CompareInput? left, CompareInput? right, ComparePlan? current = null)
    {
        await using var setup = new CompareSetup(shell, current);
        string[] sides =
        [
            .. Array.ConvertAll([Source, FilePath, Table, Version], static field => LeftSide + field),
            .. Array.ConvertAll([Source, FilePath, Table, Version], static field => RightSide + field),
        ];
        FormField[] fields =
        [
            .. setup.SideFields(LeftSide, left, null, null),
            .. setup.SideFields(RightSide, right, left?.Session, left?.Item?.Name),
            FormField.Columns(Key, "Columns that identify a row") with
            {
                DependsOn = sides,
                Load = (values, token) => setup.ColumnsAsync(values, static plan => plan.Key, token),
                Validate = static values => values.Columns(Key).Count == 0 ? "Select the columns that identify a row." : null,
            },
            FormField.Columns(Columns, "Columns to compare") with
            {
                DependsOn = sides,
                Load = (values, token) => setup.ColumnsAsync(values, static plan => plan.Columns, token),
            },
        ];
        if (await FormDialog.ShowAsync(shell, new("Compare data", "Compare", fields) { Submit = (values, _, token) => setup.AcceptAsync(values, token) }) is null)
        {
            return null;
        }

        await setup.KeepAsync();
        return setup._plan;
    }

    /// <summary>Lists the versions of a source.</summary>
    /// <param name="session">Source, or null.</param>
    /// <returns>The current version and the pinned ones.</returns>
    private static FormChoice[] Versions(IDataSession? session)
    {
        var choices = new List<FormChoice> { new("Current rows", string.Empty) };
        foreach (var pin in (session as NativeSession)?.Pins.Items ?? [])
        {
            choices.Add(new($"{pin.Name}, {pin.Created.ToLocalTime():g}", pin));
        }

        return [.. choices];
    }

    /// <summary>Opens a file. A backup is opened for reading only.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Source.</returns>
    private static async Task<IDataSession> OpenAsync(string path, CancellationToken cancellationToken) =>
        Path.GetExtension(path).Equals(SourceFactory.DatabaseExtension, StringComparison.OrdinalIgnoreCase)
            ? await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { IsReadOnly = true }, cancellationToken).ConfigureAwait(false)
            : await SourceFactory.OpenPathAsync(path, cancellationToken).ConfigureAwait(false);

    /// <summary>Creates the fields of a side.</summary>
    /// <param name="side">Name of the side.</param>
    /// <param name="input">Suggested value, or null.</param>
    /// <param name="other">Source that is suggested only when no other source is open, or null.</param>
    /// <param name="similar">Table name that is offered first, together with a source that has it, or null.</param>
    /// <returns>Fields.</returns>
    private FormField[] SideFields(string side, CompareInput? input, IDataSession? other, string? similar)
    {
        var sources = Sessions(other, similar).ConvertAll(static session => new FormChoice($"{session.Name} ({session.Adapter})", session));
        if (input?.Query is { } query)
        {
            sources.Insert(0, new($"Result of the query in {query.Session.Name}", query));
        }

        sources.Add(new("Another file, folder or backup…", OtherFile));
        string[] source = [side + Source, side + FilePath];
        return
        [
            FormField.Choice(side + Source, $"{side} source", [.. sources]) with { Default = (object?)input?.Query ?? input?.Session },
            FormField.OpenFile(side + FilePath, $"{side} file") with { IsRequired = true, IsVisible = values => values.Text(side + Source) == OtherFile },
            FormField.Choice(side + Table, $"{side} table or view") with
            {
                IsRequired = true,
                Default = input?.Item,
                DependsOn = source,
                Load = (values, token) => TablesAsync(values, side, input?.Item, similar, token),
                IsVisible = values => values.Choice<RowsOffer>(side + Source) is null,
            },
            FormField.Choice(side + Version, $"{side} version") with
            {
                Default = input?.Pin,
                DependsOn = source,
                Load = (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(Versions(values.Choice<IDataSession>(side + Source))),
                IsVisible = values => values.Choice<IDataSession>(side + Source) is NativeSession { Pins.Items.Count: > 0 },
            },
        ];
    }

    /// <summary>Lists the open sources, the most likely one first.</summary>
    /// <param name="other">Source that comes last, or null.</param>
    /// <param name="similar">Name of the table on the other side, or null. Its partner usually has the same name.</param>
    /// <returns>Sources.</returns>
    private List<IDataSession> Sessions(IDataSession? other, string? similar)
    {
        var sessions = new List<IDataSession>(_shell.Sources.Items);
        if (other is not null && sessions.Remove(other))
        {
            sessions.Add(other);
        }

        var partner = similar is null ? -1 : sessions.FindIndex(session => !ReferenceEquals(session, other) && _shell.Explorer.FindTable(session, similar) is not null);
        if (partner > 0)
        {
            var session = sessions[partner];
            sessions.RemoveAt(partner);
            sessions.Insert(0, session);
        }

        return sessions;
    }

    /// <summary>Lists the tables of the selected source.</summary>
    /// <param name="values">Input.</param>
    /// <param name="side">Name of the side.</param>
    /// <param name="selected">Suggested table, or null.</param>
    /// <param name="similar">Table name that is offered first, or null.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Tables and views.</returns>
    private async Task<IReadOnlyList<FormChoice>> TablesAsync(FormValues values, string side, CatalogItem? selected, string? similar, CancellationToken cancellationToken)
    {
        var choices = new List<FormChoice>();
        if (await SessionAsync(values, side, cancellationToken).ConfigureAwait(false) is not { } session)
        {
            return choices;
        }

        await foreach (var item in RelationList.ReadAsync(session, null, cancellationToken).ConfigureAwait(false))
        {
            var isSelected = item.Name == selected?.Name && item.Schema == selected.Schema && item.Database == selected.Database;
            var choice = new FormChoice(item.Schema is null ? item.Name : $"{item.Schema}.{item.Name}", isSelected ? selected : item);
            choices.Insert(item.Name.Equals(similar, StringComparison.OrdinalIgnoreCase) ? 0 : choices.Count, choice);
        }

        return choices;
    }

    /// <summary>Gets the selected source and opens a file when necessary.</summary>
    /// <param name="values">Input.</param>
    /// <param name="side">Name of the side.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Source, or null when none is selected.</returns>
    private async Task<IDataSession?> SessionAsync(FormValues values, string side, CancellationToken cancellationToken)
    {
        if (values.Text(side + Source) != OtherFile)
        {
            return values.Choice<IDataSession>(side + Source);
        }

        var path = values.Text(side + FilePath);
        if (!Path.Exists(path))
        {
            return null;
        }

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_shell.Sources.Find(full) is { } open)
            {
                return open;
            }

            if (_files.Find(opened => opened.Location == full) is { } known)
            {
                return known;
            }

            var session = await OpenAsync(full, cancellationToken).ConfigureAwait(false);
            _files.Add(session);
            return session;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>Gets a side.</summary>
    /// <param name="values">Input.</param>
    /// <param name="side">Name of the side.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Side, or null when it is incomplete.</returns>
    private async Task<CompareInput?> InputAsync(FormValues values, string side, CancellationToken cancellationToken)
    {
        if (values.Choice<RowsOffer>(side + Source) is { } query)
        {
            return CompareInput.From(query);
        }

        var session = await SessionAsync(values, side, cancellationToken).ConfigureAwait(false);
        return session is not null && values.Choice<CatalogItem>(side + Table) is { } item
            ? new(session, item) { Pin = values.Choice<SnapshotPin>(side + Version) }
            : null;
    }

    /// <summary>Describes both sides with the suggested key and columns.</summary>
    /// <param name="values">Input.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Plan, or null when a side is incomplete.</returns>
    private async Task<ComparePlan?> PlanAsync(FormValues values, CancellationToken cancellationToken)
    {
        var left = await InputAsync(values, LeftSide, cancellationToken).ConfigureAwait(false);
        var right = await InputAsync(values, RightSide, cancellationToken).ConfigureAwait(false);
        return left is null || right is null
            ? null
            : ComparePlan.Suggest(
                await CompareTable.OpenAsync(left, cancellationToken).ConfigureAwait(false),
                await CompareTable.OpenAsync(right, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Lists the common columns.</summary>
    /// <param name="values">Input.</param>
    /// <param name="selected">Gets the selected ones.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Columns with their types.</returns>
    /// <exception cref="InputException">No column has the same name on both sides.</exception>
    private async Task<IReadOnlyList<FormChoice>> ColumnsAsync(FormValues values, Func<ComparePlan, IReadOnlyList<string>> selected, CancellationToken cancellationToken)
    {
        if (await PlanAsync(values, cancellationToken).ConfigureAwait(false) is not { } plan)
        {
            return [];
        }

        var common = ComparePlan.Common(plan.Left.Side.Table, plan.Right.Side.Table);
        if (common.Count == 0)
        {
            throw new InputException("The two sides have no column with the same name.");
        }

        // The key and columns stay selected while the sides stay the same.
        var isKnown = _current is { } current && current.Left.Input.IsSame(plan.Left.Input) && current.Right.Input.IsSame(plan.Right.Input);
        var chosen = new HashSet<string>(selected(isKnown ? _current! : plan), StringComparer.Ordinal);
        return common.ConvertAll(name => new FormChoice(name, null, plan.Left.Side.Table.Column(name)?.Type ?? string.Empty, chosen.Contains(name)));
    }

    /// <summary>Keeps the choices of the user.</summary>
    /// <param name="values">Input.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the work.</returns>
    /// <exception cref="InputException">A side is missing.</exception>
    private async Task AcceptAsync(FormValues values, CancellationToken cancellationToken)
    {
        var plan = await PlanAsync(values, cancellationToken).ConfigureAwait(false) ?? throw new InputException("Choose both sides.");
        if (plan.Left.Input.IsSame(plan.Right.Input))
        {
            throw new InputException("Both sides are the same. Choose another table or version for one of them.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        _plan = plan with { Key = values.Columns(Key), Columns = values.Columns(Columns) };
    }

    /// <summary>Shows the compared files among the open sources, which close them later.</summary>
    /// <returns>Completion of the work.</returns>
    private async Task KeepAsync()
    {
        foreach (var session in (IDataSession?[])[_plan?.Left.Input.Session, _plan?.Right.Input.Session])
        {
            if (session is not null && _files.Remove(session))
            {
                await _shell.Sources.AddAsync(session, null);
            }
        }
    }
}
