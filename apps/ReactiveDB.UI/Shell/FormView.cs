// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>Shows the fields of a form with an optional SQL preview.</summary>
internal sealed class FormView : UserControl, IDisposable
{
    /// <summary>Space between fields.</summary>
    private const double FieldGap = 10;

    /// <summary>Largest height of the preview.</summary>
    private const double PreviewHeight = 170;

    /// <summary>Description of the form.</summary>
    private readonly FormSpec _spec;

    /// <summary>Fields in display order.</summary>
    private readonly List<FormInput> _inputs = [];

    /// <summary>Latest values of the fields that a load depends on.</summary>
    private readonly Dictionary<string, object?[]> _loaded = [];

    /// <summary>Texts of these values, which tell whether another value still means the same.</summary>
    private readonly Dictionary<string, object?[]> _shown = [];

    /// <summary>Stops the loads of a field when newer ones start.</summary>
    private readonly Dictionary<string, CancellationTokenSource> _loading = [];

    /// <summary>Latest load of each field, which may still run.</summary>
    private readonly Dictionary<string, Task> _loads = [];

    /// <summary>Fields whose offered values were read for the present values of the fields that they depend on.</summary>
    private readonly HashSet<string> _offered = [];

    /// <summary>Fields whose offered values are read again, although nothing that they depend on has changed.</summary>
    private readonly HashSet<string> _outdated = [];

    /// <summary>Previewed SQL, or null when the form has none.</summary>
    private TextBox? _preview;

    /// <summary>One while an update is scheduled.</summary>
    private int _pending;

    /// <summary>Whether problems are visible because the user has submitted the form.</summary>
    private bool _checks;

    /// <summary>Whether the last check marked a field that was not corrected yet.</summary>
    private bool _isMarked;

    /// <summary>Whether the form is closed.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="FormView"/> class.</summary>
    /// <param name="spec">Description.</param>
    private FormView(FormSpec spec) => _spec = spec;

    /// <summary>Gets the current values.</summary>
    internal FormValues Values
    {
        get
        {
            var values = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var input in _inputs)
            {
                if (input.Field.IsInput)
                {
                    values[input.Field.Id] = input.Read();
                }
            }

            return new(values);
        }
    }

    /// <summary>Gets or sets the action that runs when the last marked problem was corrected.</summary>
    internal Action? Corrected { get; set; }

    /// <summary>Gets the previewed SQL, or an empty string.</summary>
    internal string Sql { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public void Dispose()
    {
        _closed = true;
        foreach (var source in _loading.Values)
        {
            source.Cancel();
            source.Dispose();
        }

        _loading.Clear();
    }

    /// <summary>Creates the view.</summary>
    /// <param name="spec">Description.</param>
    /// <param name="files">File dialogs.</param>
    /// <param name="edit">Opens the previewed SQL in an editor, or null when that is not possible.</param>
    /// <returns>The view.</returns>
    internal static FormView Create(FormSpec spec, Files files, Action? edit)
    {
        var view = new FormView(spec);
        var fields = new StackPanel { Spacing = FieldGap };
        if (spec.Text.Length != 0)
        {
            fields.Children.Add(Build.Text(spec.Text));
        }

        var factory = new FormInputs(files, view.Schedule);
        foreach (var field in spec.Fields)
        {
            var input = factory.Create(field);
            view._inputs.Add(input);
            if (field is { LoadsWhenOpened: true, Load: { } load } && input.Editor is ComboBox box)
            {
                box.DropDownOpened += (_, _) => view.LoadOpened(input, load);
            }

            fields.Children.Add(input.View);
        }

        if (spec.Sql is not null)
        {
            fields.Children.Add(view.CreatePreview(edit));
        }

        view.Content = fields;
        view.Update();
        return view;
    }

    /// <summary>Moves the keyboard to a field.</summary>
    /// <param name="id">Field.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Focus(string id) => _inputs.Find(input => input.Field.Id == id)?.Focus();

    /// <summary>Applies suggestions and visibility again after something outside the form has changed.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Refresh() => Schedule();

    /// <summary>Offers other values in a field. All other fields stay as they are.</summary>
    /// <param name="id">Field.</param>
    /// <param name="choices">Offered values.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Offer(string id, IReadOnlyList<FormChoice> choices) => _inputs.Find(input => input.Field.Id == id)?.Offer(choices);

    /// <summary>Reads the offered values again after the data has changed. The chosen values stay.</summary>
    internal void Reload()
    {
        _outdated.UnionWith(_loaded.Keys);
        Schedule();
    }

    /// <summary>Waits until every offered value was read, so that a quick answer is not taken for a missing one.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Completion when nothing is read any more.</returns>
    internal async Task WhenLoadedAsync(CancellationToken cancellationToken)
    {
        ApplyPending();
        while (Array.Find([.. _loads.Values], static load => !load.IsCompleted) is { } running)
        {
            await running.WaitAsync(cancellationToken);

            // The values that were read can start the load of another field.
            ApplyPending();
        }
    }

    /// <summary>Checks every visible field, shows the problems and moves the keyboard to the first one.</summary>
    /// <returns>Whether the values can be used.</returns>
    internal bool Validate()
    {
        _checks = true;

        // A suggested value can be about to appear.
        ApplyPending();
        var first = ShowProblems(Values);
        _isMarked = first is not null;
        if (first is null)
        {
            return true;
        }

        // The body is disabled while the action runs, so the keyboard moves after it has ended.
        Dispatcher.UIThread.Post(first.Focus, DispatcherPriority.Input);
        return false;
    }

    /// <summary>Schedules one update for all changes of a moment.</summary>
    private void Schedule()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 0)
        {
            Dispatcher.UIThread.Post(RunUpdate, DispatcherPriority.Input);
        }
    }

    /// <summary>Applies scheduled changes now.</summary>
    private void ApplyPending()
    {
        if (Volatile.Read(ref _pending) != 0)
        {
            RunUpdate();
        }
    }

    /// <summary>Applies the scheduled changes unless the form has closed.</summary>
    private void RunUpdate()
    {
        _ = Interlocked.Exchange(ref _pending, 0);
        if (!_closed)
        {
            Update();
        }
    }

    /// <summary>Applies the current values to visibility, offered values, problems and the preview.</summary>
    private void Update()
    {
        var values = Values;
        foreach (var input in _inputs)
        {
            ShowInput(input, values);
        }

        if (_checks && ShowProblems(values) is null && _isMarked)
        {
            _isMarked = false;
            Corrected?.Invoke();
        }

        ShowSql(values);
        _spec.Changed?.Invoke(values);
    }

    /// <summary>Applies the current values to one field.</summary>
    /// <param name="input">Field.</param>
    /// <param name="values">Current values.</param>
    private void ShowInput(FormInput input, FormValues values)
    {
        input.View.IsVisible = input.Field.IsVisible?.Invoke(values) ?? true;
        if (input.Field.Suggest is { } suggest)
        {
            input.Propose(suggest(values));
        }

        if (input.Field.Hint is { } hint)
        {
            input.Explain(hint(values));
        }

        if (input.Field is { LoadsWhenOpened: false, Load: { } load } && input.View.IsVisible && NeedsLoad(input, values))
        {
            _loads[input.Field.Id] = LoadAsync(input, load, values);
        }
    }

    /// <summary>Shows the problem of every visible field.</summary>
    /// <param name="values">Current values.</param>
    /// <returns>The first field with a problem, or null.</returns>
    private FormInput? ShowProblems(FormValues values)
    {
        FormInput? first = null;
        foreach (var input in _inputs)
        {
            var problem = input.View.IsVisible && input.Field.IsInput ? input.Check(values) : null;
            input.Show(problem);
            first ??= problem is null ? null : input;
        }

        return first;
    }

    /// <summary>Reads the offered values of a list that the user has opened.</summary>
    /// <param name="input">Field.</param>
    /// <param name="load">Reads the values.</param>
    private void LoadOpened(FormInput input, Func<FormValues, CancellationToken, Task<IReadOnlyList<FormChoice>>> load)
    {
        var values = Values;
        if (NeedsLoad(input, values))
        {
            _loads[input.Field.Id] = LoadAsync(input, load, values);
        }
    }

    /// <summary>Reports whether the fields that a load depends on have changed, or the data has.</summary>
    /// <param name="input">Field with a load.</param>
    /// <param name="values">Current values.</param>
    /// <returns>Whether to load.</returns>
    private bool NeedsLoad(FormInput input, FormValues values)
    {
        var field = input.Field;
        var (current, shown) = (new object?[field.DependsOn.Count], new object?[field.DependsOn.Count]);
        for (var index = 0; index < current.Length; index++)
        {
            var id = field.DependsOn[index];
            current[index] = values[id];
            shown[index] = _inputs.Find(other => other.Field.Id == id)?.Shown?.Invoke() ?? current[index];
        }

        var isOutdated = _outdated.Remove(field.Id);
        if (_loaded.TryGetValue(field.Id, out var previous) && previous.AsSpan().SequenceEqual(current))
        {
            return isOutdated;
        }

        _loaded[field.Id] = current;
        _ = _offered.Remove(field.Id);
        if (!_shown.TryGetValue(field.Id, out var before) || !before.AsSpan().SequenceEqual(shown))
        {
            input.Renew?.Invoke();
        }

        _shown[field.Id] = shown;
        return true;
    }

    /// <summary>Reads offered values on a worker thread.</summary>
    /// <param name="input">Field.</param>
    /// <param name="load">Reads the values.</param>
    /// <param name="values">Current values.</param>
    /// <returns>Completion of the load.</returns>
    private async Task LoadAsync(FormInput input, Func<FormValues, CancellationToken, Task<IReadOnlyList<FormChoice>>> load, FormValues values)
    {
        // This load takes the place of the earlier one before it waits, because the next change can come while the earlier one stops.
        _ = _loading.Remove(input.Field.Id, out var earlier);
        var source = new CancellationTokenSource();
        _loading[input.Field.Id] = source;
        var token = source.Token;
        if (earlier is not null)
        {
            await earlier.CancelAsync();
            earlier.Dispose();
        }

        try
        {
            var choices = await Task.Run(() => load(values, token), token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            _ = _offered.Add(input.Field.Id);
            input.Offer(choices);
            input.Show(input.Field.Kind is FieldKind.Choice ? input.Reject() : null);
            Schedule();
        }
        catch (Exception error)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            if (!_offered.Contains(input.Field.Id))
            {
                input.Offer([]);
            }

            input.Show(ErrorText.For(error));
            if (input.Field.LoadsWhenOpened)
            {
                // Opening the list again tries again.
                _ = _outdated.Add(input.Field.Id);
            }
        }
    }

    /// <summary>Creates the preview.</summary>
    /// <param name="edit">Opens the SQL in an editor.</param>
    /// <returns>The panel.</returns>
    private StackPanel CreatePreview(Action? edit)
    {
        _preview = new() { IsReadOnly = true, AcceptsReturn = true, FontFamily = Build.Monospace, TextWrapping = TextWrapping.Wrap, MaxHeight = PreviewHeight };
        AutomationProperties.SetName(_preview, "SQL preview");
        var buttons = Build.Row(Build.Action("Copy", "Copy the SQL", () => CopyAsync().Watch()));
        if (edit is not null)
        {
            buttons.Children.Add(Build.Action("Open in editor", "Close this dialog and continue with the SQL", edit));
        }

        var panel = new StackPanel { Spacing = Build.Gap };
        panel.Children.AddRange([Build.Text("SQL that will run", Palette.Muted), _preview, buttons]);
        return panel;
    }

    /// <summary>Copies the previewed SQL.</summary>
    /// <returns>Completion of the copy.</returns>
    private Task CopyAsync() => TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? clipboard.SetTextAsync(Sql) : Task.CompletedTask;

    /// <summary>Writes the SQL of the current values, or the reason that it is not complete.</summary>
    /// <param name="values">Current values.</param>
    private void ShowSql(FormValues values)
    {
        if (_preview is null || _spec.Sql is null)
        {
            return;
        }

        try
        {
            Sql = _spec.Sql(values);
            _preview.Text = Sql;
        }
        catch (Exception error)
        {
            Sql = string.Empty;
            _preview.Text = $"-- {ErrorText.For(error)}";
        }
    }
}
