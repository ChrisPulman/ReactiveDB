// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Transfer;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Transfer;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Chooses files or pasted text, how they are read, and where their rows go.</summary>
internal sealed class ImportView : UserControl, IDisposable
{
    /// <summary>Selected files.</summary>
    private readonly DataBox _data;

    /// <summary>Choice between the tables inside the files.</summary>
    private readonly ComboBox _items = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };

    /// <summary>Label and choice, hidden when there is only one.</summary>
    private readonly StackPanel _itemField;

    /// <summary>Remark about the files.</summary>
    private readonly TextBlock _notice = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Holds the form that tells how rows are read.</summary>
    private readonly ContentControl _readingHost = new() { Focusable = false };

    /// <summary>Asks for files.</summary>
    private readonly Files _files;

    /// <summary>Opens files.</summary>
    private readonly LatestWork _opening = new();

    /// <summary>Opened files, or null.</summary>
    private ImportSource? _source;

    /// <summary>Form that tells how rows are read, or null.</summary>
    private FormView? _readingForm;

    /// <summary>Whether other files are being opened, so that the choices for the earlier ones have no effect.</summary>
    private bool _isOpening;

    /// <summary>Number of the data that was chosen last.</summary>
    private int _choice;

    /// <summary>Options of the form before the user changed them for the data that was chosen last, or null.</summary>
    private FormValues? _before;

    /// <summary>Whether options that the user has changed stay in the next form, because they were meant for its rows.</summary>
    private bool _keepsReading;

    /// <summary>What was read last.</summary>
    private (ImportItem? Item, ImportReading? Reading, ImportCulture? Culture) _current;

    /// <summary>Initializes a new instance of the <see cref="ImportView"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Destination source.</param>
    /// <param name="target">Selected entry of the source, or null.</param>
    /// <param name="paths">First files.</param>
    private ImportView(AppShell shell, IDataSession session, CatalogItem? target, IReadOnlyList<string> paths)
    {
        _files = shell.Files;
        _data = DataBox.Create(_files, paths, () => _ = OpenAsync());
        _itemField = Build.Field("Rows from", _items);
        Store = StorePanel.Create(shell, session, target, _itemField, _readingHost);
    }

    /// <summary>Gets the destination with its preview.</summary>
    internal StorePanel Store { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        _opening.Dispose();
        _readingForm?.Dispose();
        Store.Dispose();
        _data.Dispose();
        _ = CloseAsync(_source);
    }

    /// <summary>Creates the view.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Destination source.</param>
    /// <param name="target">Selected entry of the source, or null.</param>
    /// <param name="paths">First files.</param>
    /// <returns>The view.</returns>
    internal static ImportView Create(AppShell shell, IDataSession session, CatalogItem? target, IReadOnlyList<string> paths)
    {
        var view = new ImportView(shell, session, target, paths);
        view._items.SelectionChanged += (_, _) => view.SelectItem();
        view._itemField.IsVisible = false;
        view._notice.IsVisible = false;
        var layout = new StackPanel { Spacing = StorePanel.PartGap };
        layout.Children.AddRange([view._data, view._notice, view.Store]);
        view.Content = layout;
        view.Store.Tell("Choose a file, a folder, or paste text.");
        if (paths.Count != 0)
        {
            _ = view.OpenAsync();
        }

        return view;
    }

    /// <summary>Moves the keyboard to the first field.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Start() => _data.Start();

    /// <summary>Closes files.</summary>
    /// <param name="source">Files, or null.</param>
    /// <returns>Completion of the work.</returns>
    private static async Task CloseAsync(ImportSource? source)
    {
        if (source is not null)
        {
            await source.DisposeAsync();
        }
    }

    /// <summary>Opens the chosen files.</summary>
    /// <returns>Completion of the work.</returns>
    private async Task OpenAsync()
    {
        var isSame = _data.Choice == _choice;
        _choice = _data.Choice;
        if (!isSame && !_isOpening)
        {
            // What the user changes from now on belongs to the other data.
            _before = _readingForm?.Values;
        }

        Store.Stop(isSame);
        _isOpening = true;
        _itemField.IsEnabled = false;
        if (_data.IsEmpty)
        {
            _opening.Cancel();
            Clear("Choose a file, a folder, or paste text.", false);
            return;
        }

        Store.Tell("Reading…");
        var resolve = _data.Resolve();
        try
        {
            var (isLatest, source) = await _opening.RunAsync(async token => await ImportSource.OpenAsync(await resolve(token).ConfigureAwait(false), token).ConfigureAwait(false));
            if (!isLatest || source is null)
            {
                await CloseAsync(source);
                return;
            }

            var earlier = _source;
            (_source, _isOpening) = (source, false);
            _notice.Text = source.Notice;
            _notice.IsVisible = !string.IsNullOrEmpty(source.Notice);
            _itemField.IsVisible = source.Items.Count > 1;
            _itemField.IsEnabled = true;
            _keepsReading = true;
            _items.ItemsSource = source.Items;
            _items.SelectedIndex = 0;
            _keepsReading = false;
            await CloseAsync(earlier);
        }
        catch (Exception error)
        {
            Clear(ErrorText.For(error), true);
        }
    }

    /// <summary>Removes everything that depends on the files.</summary>
    /// <param name="text">Message.</param>
    /// <param name="isProblem">Whether something is wrong.</param>
    private void Clear(string text, bool isProblem)
    {
        _isOpening = false;
        _current = default;
        _notice.IsVisible = false;
        _itemField.IsVisible = false;
        _items.ItemsSource = null;
        _readingHost.Content = null;
        _readingForm?.Dispose();
        (_readingForm, _before) = (null, null);
        Store.Clear(text, isProblem);
    }

    /// <summary>Shows the options of the selected rows. What the user has already changed for them stays, and so does the keyboard.</summary>
    private void SelectItem()
    {
        if (_items.SelectedItem is not ImportItem item)
        {
            return;
        }

        var place = NamedPlace.Of(_readingHost);
        var (before, after) = _keepsReading ? (_before, _readingForm?.Values) : (null, null);
        _readingForm?.Dispose();
        _readingForm = null;
        var spec = ImportForms.Reading(item, _ => Changed());
        var form = FormView.Create(spec, _files, null);
        _before = form.Values;
        if (before is not null && after is not null)
        {
            form.Dispose();
            form = FormView.Create(ImportForms.Keep(spec, before, after), _files, null);
        }

        AutomationProperties.SetName(form, "How the data is read");
        _readingForm = form;
        _readingHost.Content = form;
        if (place is not null)
        {
            _readingHost.UpdateLayout();
            _ = place.Return();
        }

        Changed();
    }

    /// <summary>Reads the rows again when an option has changed.</summary>
    private void Changed()
    {
        if (_isOpening || _readingForm is null || _items.SelectedItem is not ImportItem item)
        {
            return;
        }

        var source = (_choice, item.Name);
        try
        {
            var values = _readingForm.Values;
            var wanted = (Item: item, Reading: ImportForms.ReadingOf(item, values), Culture: ImportForms.CultureOf(values));
            if (wanted == _current)
            {
                return;
            }

            var isSame = _current.Item == item && _current.Reading == wanted.Reading;
            _current = wanted;
            Store.Load(token => item.OpenAsync(wanted.Reading, token), wanted.Culture, source, isSame);
        }
        catch (InputException error)
        {
            _current = default;
            Store.Refuse(error.Message, source);
        }
    }
}
