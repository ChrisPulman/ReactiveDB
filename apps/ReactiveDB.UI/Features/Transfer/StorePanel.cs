// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Transfer;
using ReactiveDB.UI.Views.Transfer;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Chooses where rows go and shows at once how the first ones will be stored. Imports and copies share it.</summary>
internal sealed class StorePanel : UserControl, IDisposable
{
    /// <summary>Space between parts.</summary>
    internal const double PartGap = 10;

    /// <summary>Application with the open sources.</summary>
    private readonly AppShell _shell;

    /// <summary>Holds the destination form.</summary>
    private readonly ContentControl _host = new() { Focusable = false };

    /// <summary>Column list.</summary>
    private readonly MappingList _mapping;

    /// <summary>First rows.</summary>
    private readonly ImportPreview _preview;

    /// <summary>Reads rows and definitions.</summary>
    private readonly LatestWork _reading = new();

    /// <summary>Converts the first rows.</summary>
    private readonly LatestWork _converting = new();

    /// <summary>Destination form.</summary>
    private FormView _destination;

    /// <summary>Destination source.</summary>
    private IDataSession _session;

    /// <summary>Reads the rows, or null until they are chosen.</summary>
    private Func<CancellationToken, Task<RawRows>>? _open;

    /// <summary>Chosen way of writing dates and numbers, or null to detect it.</summary>
    private ImportCulture? _wanted;

    /// <summary>Existing table that was described last, or null.</summary>
    private CatalogItem? _described;

    /// <summary>What identifies the source of the rows, or null when there is only one.</summary>
    private object? _source;

    /// <summary>Rows to store, or null until they are read.</summary>
    private RawRows? _rows;

    /// <summary>Existing destination, or null for a new table.</summary>
    private TableModel? _table;

    /// <summary>Way of writing dates and numbers.</summary>
    private ImportCulture _culture = ImportCulture.All[0];

    /// <summary>Initializes a new instance of the <see cref="StorePanel"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Destination source.</param>
    /// <param name="target">Selected entry of the destination, or null.</param>
    private StorePanel(AppShell shell, IDataSession session, CatalogItem? target)
    {
        _shell = shell;
        _session = session;
        _preview = ImportPreview.Create(shell.Work.Report);
        _mapping = MappingList.Create(() => _ = ConvertAsync());
        _destination = CreateForm(target);
    }

    /// <summary>Gets a signal that tells whether rows can be stored.</summary>
    internal StateSignal<bool> Ready { get; } = new(false);

    /// <summary>Gets the destination source.</summary>
    internal IDataSession Session => _session;

    /// <inheritdoc/>
    public void Dispose()
    {
        _reading.Dispose();
        _converting.Dispose();
        _destination.Dispose();
        _preview.Dispose();
        Ready.Dispose();
    }

    /// <summary>Creates the panel.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Destination source.</param>
    /// <param name="target">Selected entry of the destination, or null.</param>
    /// <param name="above">Controls above the destination.</param>
    /// <returns>The panel.</returns>
    internal static StorePanel Create(AppShell shell, IDataSession session, CatalogItem? target, params ReadOnlySpan<Control> above)
    {
        var view = new StorePanel(shell, session, target);
        var form = new StackPanel { Spacing = PartGap };
        form.Children.AddRange([.. above, view._host]);
        var result = new StackPanel { Spacing = PartGap };
        result.Children.AddRange([view._preview, view._mapping]);
        view._host.Content = view._destination;
        view.Content = SideBySide.Create(form, result);
        return view;
    }

    /// <summary>Changes the destination source.</summary>
    /// <param name="session">Destination source.</param>
    internal void Use(IDataSession session)
    {
        if (ReferenceEquals(session, _session))
        {
            return;
        }

        _session = session;
        _destination.Dispose();
        _destination = CreateForm(null);
        _host.Content = _destination;
        _ = ReadAsync(_rows);
    }

    /// <summary>Reads other rows.</summary>
    /// <param name="open">Reads the first rows on a worker thread.</param>
    /// <param name="culture">Way of writing dates and numbers, or null to detect it.</param>
    /// <param name="source">What identifies the source, or null when there is only one. While it is the same, what the user changed in the list of columns stays.</param>
    /// <param name="isSame">Whether the rows are the same as before.</param>
    internal void Load(Func<CancellationToken, Task<RawRows>> open, ImportCulture? culture, object? source = null, bool isSame = false)
    {
        _open = open;
        _wanted = culture;
        _source = source;
        _ = ReadAsync(isSame ? _rows : null);
    }

    /// <summary>Shows a message above the preview.</summary>
    /// <param name="text">Message.</param>
    /// <param name="isProblem">Whether something is wrong.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Tell(string text, bool isProblem = false) => _preview.Tell(text, isProblem);

    /// <summary>Forgets the rows and stops reading them, because others are being chosen.</summary>
    /// <param name="keepsColumns">Whether the source stays the same, so that the list of columns can still be used.</param>
    internal void Stop(bool keepsColumns)
    {
        _reading.Cancel();
        _converting.Cancel();
        Ready.Value = false;
        _open = null;
        _rows = null;
        _mapping.IsEnabled = keepsColumns;
    }

    /// <summary>Tells that the rows cannot be read with the present options. The columns of the same source stay, because the user is about to correct the option.</summary>
    /// <param name="text">What is wrong.</param>
    /// <param name="source">What identifies the source.</param>
    internal void Refuse(string text, object? source)
    {
        if (!_mapping.Shows(source))
        {
            Clear(text, true);
            return;
        }

        Stop(true);
        _preview.Tell(text, true);
    }

    /// <summary>Removes the rows.</summary>
    /// <param name="text">Message.</param>
    /// <param name="isProblem">Whether something is wrong.</param>
    internal void Clear(string text, bool isProblem)
    {
        Stop(true);
        _mapping.Clear();
        _preview.Show(null, null);
        _preview.Tell(text, isProblem);
    }

    /// <summary>Checks the input and describes what is stored.</summary>
    /// <returns>Description.</returns>
    /// <exception cref="InputException">Something is missing.</exception>
    internal ImportPlan CreatePlan()
    {
        if (_rows is null)
        {
            throw new InputException("Choose the data first.");
        }

        if (!_destination.Validate())
        {
            throw new InputException("Correct the marked field.");
        }

        var plan = Describe();
        return plan.Problem() is { } problem ? throw new InputException(problem) : plan;
    }

    /// <summary>Creates the destination form.</summary>
    /// <param name="target">Selected entry of the destination, or null.</param>
    /// <returns>Form.</returns>
    private FormView CreateForm(CatalogItem? target)
    {
        var form = FormView.Create(ImportForms.Destination(_session, target, SuggestName, () => _rows is { Table: not null }, _ => Changed()), _shell.Files, null);
        form.Corrected = _shell.Dialogs.ClearFailure;
        return form;
    }

    /// <summary>Suggests the name of a new table.</summary>
    /// <returns>Name.</returns>
    private string SuggestName()
    {
        if (_rows is null)
        {
            return string.Empty;
        }

        if (_rows.Table is not { } table)
        {
            return NativeNames.Nearest(Path.GetFileNameWithoutExtension(_rows.Name), "imported");
        }

        var name = ImportMapping.Name(table.Item.Name, TransferSource.ProviderOf(_session));
        return ReferenceEquals(_rows.Origin, _session) ? $"{name}_copy" : name;
    }

    /// <summary>Describes what is stored with the current input, even when it is incomplete.</summary>
    /// <returns>Description.</returns>
    private ImportPlan Describe()
    {
        var values = _destination.Values;
        return new(_rows!, _mapping.Columns, _session, ImportForms.ItemOf(values) ?? new(CatalogKind.Table, string.Empty), ImportForms.ModeOf(values), _culture.Culture)
        {
            Table = _table,
            SkipsErrors = ImportForms.SkipsErrors(values),
            KeepsKeys = ImportForms.KeepsKeys(values),
        };
    }

    /// <summary>Reads the definition again when another table is chosen.</summary>
    private void Changed()
    {
        if (_open is null)
        {
            return;
        }

        var values = _destination.Values;
        var table = ImportForms.IsExisting(values) ? ImportForms.ItemOf(values) : null;
        if (table != _described)
        {
            _ = ReadAsync(_rows);
        }
    }

    /// <summary>Reads the first rows and finds the destination of every column.</summary>
    /// <param name="known">Rows that are still valid, or null.</param>
    /// <returns>Completion of the work.</returns>
    private async Task ReadAsync(RawRows? known)
    {
        if (_open is not { } open)
        {
            return;
        }

        Ready.Value = false;
        _preview.Tell("Reading…");
        var values = _destination.Values;
        var (session, culture, source) = (_session, _wanted, _source);
        var table = _described = ImportForms.IsExisting(values) ? ImportForms.ItemOf(values) : null;
        try
        {
            var (isLatest, answer) = await _reading.RunAsync(async token =>
            {
                var rows = known ?? await open(token).ConfigureAwait(false);
                var model = table is null ? null : await session.DescribeAsync(table, token).ConfigureAwait(false);
                var used = culture ?? ImportCulture.Detect(rows);
                var columns = model is null
                    ? ImportMapping.ForNew(rows, used.Culture, TransferSource.ProviderOf(session), TableCopy.AreSame(rows.Origin, session))
                    : ImportMapping.ForExisting(rows, model);
                return (Rows: rows, Table: model, Culture: used, Columns: columns);
            });
            if (!isLatest)
            {
                return;
            }

            if (answer.Rows.Columns.Count == 0)
            {
                Clear("There are no rows to import.", true);
                return;
            }

            (_rows, _table, _culture) = (answer.Rows, answer.Table, answer.Culture);
            _mapping.Show(answer.Columns, answer.Rows, answer.Table, session.Dialect.Types, source);
            _mapping.IsEnabled = true;
            _destination.Refresh();
            Ready.Value = true;
            await ConvertAsync();
        }
        catch (Exception error)
        {
            // The rows can still be read again, for example when another table is chosen.
            Clear(ErrorText.For(error), true);
            (_open, _rows) = (open, known);
        }
    }

    /// <summary>Shows the first rows as they will be stored.</summary>
    /// <returns>Completion of the work.</returns>
    private async Task ConvertAsync()
    {
        if (_rows is not { } rows)
        {
            return;
        }

        try
        {
            var plan = Describe();
            var (isLatest, sample) = await _converting.RunAsync(_ => Task.FromResult(ImportSample.Create(plan)));
            if (isLatest)
            {
                _preview.Show(sample, rows.Count);
            }
        }
        catch (Exception error)
        {
            _preview.Tell(ErrorText.For(error), true);
        }
    }
}
