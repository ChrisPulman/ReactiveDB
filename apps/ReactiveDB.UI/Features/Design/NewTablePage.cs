// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Designs and creates a table.</summary>
internal sealed class NewTablePage : IPage
{
    /// <summary>Width of the fields above the designer.</summary>
    private const double FieldWidth = 220;

    /// <summary>Space around the fields.</summary>
    private const double Space = 10;

    /// <summary>Title of a page without a table name.</summary>
    private const string Untitled = "New table";

    /// <summary>The application.</summary>
    private readonly AppShell _shell;

    /// <summary>Table whose definition is copied, or null.</summary>
    private readonly TableModel? _template;

    /// <summary>Editor of the parts.</summary>
    private readonly TableDesigner _designer;

    /// <summary>Name of the table.</summary>
    private readonly TextBox _name = new() { Width = FieldWidth, IsUndoEnabled = false };

    /// <summary>Schema of the table.</summary>
    private readonly ComboBox _schema = new() { Width = FieldWidth };

    /// <summary>Whether the rows of the copied table are copied too.</summary>
    private readonly CheckBox _copy = new();

    /// <summary>The latest review.</summary>
    private readonly SingleWork _review;

    /// <summary>Whether the table was created.</summary>
    private bool _isDone;

    /// <summary>Whether the page was closed.</summary>
    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="NewTablePage"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="key">Key of the page.</param>
    /// <param name="table">First definition.</param>
    /// <param name="template">Table whose definition is copied, or null.</param>
    private NewTablePage(AppShell shell, IDataSession session, string key, TableModel table, TableModel? template)
    {
        _shell = shell;
        _review = new(shell.Steps);
        _template = template;
        Session = session;
        Key = key;
        Title = new(new(Untitled, session.Name));
        _designer = TableDesigner.Create(new(session.Dialect, null, table), new(EditAsync, static _ => { }, ReviewAsync, "Create table…") { IsNew = true });
    }

    /// <inheritdoc/>
    public Control View { get; private set; } = new Panel();

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session { get; }

    /// <inheritdoc/>
    public string Key { get; }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _isClosed = true;
        _designer.Design.Changed = null;
        Title.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public void Focus()
    {
        if (string.IsNullOrEmpty(_name.Text))
        {
            _ = _name.Focus();
        }
        else
        {
            _designer.FocusStart();
        }
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool HandleKey(Key key, KeyModifiers modifiers) => _designer.HandleKey(key, modifiers);

    /// <inheritdoc/>
    public async ValueTask<bool> CanCloseAsync() => _isDone
        || !Title.Value.IsChanged
        || await _shell.Dialogs.ConfirmAsync($"Discard {Title.Value.Text}?", "The table was not created yet.", "Discard table", true);

    /// <summary>Creates the page.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="key">Key of the page.</param>
    /// <param name="place">Where the table can be created.</param>
    /// <param name="template">Table whose definition is copied, or null.</param>
    /// <returns>The page.</returns>
    internal static NewTablePage Create(AppShell shell, IDataSession session, string key, DesignPlace place, TableModel? template)
    {
        var item = place.Item(CatalogKind.Table, string.Empty);
        var table = template is null ? NewTable.Create(session.Dialect, item) : NewTable.Like(session.Dialect, template, item);
        var page = new NewTablePage(shell, session, key, table, template);
        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(page.CreateHeader(place), Dock.Top));
        layout.Children.Add(page._designer);
        page.View = layout;
        page._designer.Design.Changed += page.Update;
        page.Update();
        return page;
    }

    /// <summary>Creates the fields above the designer.</summary>
    /// <param name="place">Where the table can be created.</param>
    /// <returns>The fields.</returns>
    private WrapPanel CreateHeader(DesignPlace place)
    {
        _name.PlaceholderText = _template is null ? "customers" : $"{_template.Item.Name}_copy";
        _name.TextChanged += (_, _) => Place("name", item => item with { Name = _name.Text?.Trim() ?? string.Empty });
        _name.LostFocus += (_, _) => _designer.Design.EndStep();
        _name.KeyDown += OnNameKey;
        var header = new WrapPanel { ItemSpacing = Space, LineSpacing = Build.Gap, Margin = new(Space, Space, Space, 0) };
        header.Children.Add(Build.Field("Table name", _name));
        if (place.Schemas.Count > 1)
        {
            _schema.ItemsSource = place.Schemas;
            _schema.SelectedIndex = 0;
            _schema.SelectionChanged += (_, _) => Place(null, item => item with { Schema = _schema.SelectedItem as string ?? item.Schema });
            header.Children.Add(Build.Field("Schema", _schema));
        }

        if (_template is not null)
        {
            _copy.Content = Build.Shown($"Also copy {Counts.Rows(_template)} from {_template.Item.Name}");
            _copy.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom;
            header.Children.Add(_copy);
        }

        return header;
    }

    /// <summary>Changes the name or schema of the table.</summary>
    /// <param name="field">Field that is typed in, or null.</param>
    /// <param name="change">Creates the new place.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Place(string? field, Func<CatalogItem, CatalogItem> change) => _designer.Design.Edit(field, table => NewTable.Place(table, change(table.Item)));

    /// <summary>Goes to the columns.</summary>
    /// <param name="sender">Name field.</param>
    /// <param name="e">Pressed key.</param>
    private void OnNameKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Avalonia.Input.Key.Enter || e.KeyModifiers is not KeyModifiers.None)
        {
            return;
        }

        _designer.FocusStart();
        e.Handled = true;
    }

    /// <summary>Shows the name and state of the design.</summary>
    private void Update()
    {
        var item = _designer.Design.Current.Item;
        if (item.Name != (_name.Text?.Trim() ?? string.Empty))
        {
            _name.Text = item.Name;
        }

        if (_schema.ItemsSource is not null && item.Schema != _schema.SelectedItem as string)
        {
            _schema.SelectedItem = item.Schema;
        }

        Title.Value = Title.Value with { Text = item.Name.Length == 0 ? Untitled : item.Name, IsChanged = _designer.Design.IsChanged };
    }

    /// <summary>Asks for the details of a part.</summary>
    /// <param name="line">Place of the part.</param>
    /// <returns>Place of the part after the dialog.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task<DesignLine?> EditAsync(DesignLine line) => DesignDialogs.EditAsync(_shell, Session, _designer.Design, line);

    /// <summary>Shows the statements and creates the table. One review is open at a time.</summary>
    /// <returns>Completion of the review.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task ReviewAsync() => _review.RunAsync(CheckAndCreateAsync);

    /// <summary>Shows what is missing, or the statements. Changes that are made while the source is asked are part of them too.</summary>
    /// <returns>Completion of the review.</returns>
    private async Task CheckAndCreateAsync()
    {
        try
        {
            var isOutdated = true;
            while (isOutdated && !_isClosed)
            {
                if (Check() is { } problem)
                {
                    _designer.Fail(problem);
                    return;
                }

                var requested = _designer.Design.Current;
                var plan = await PlanAsync(requested);
                isOutdated = plan is not null && !ReferenceEquals(_designer.Design.Current, requested);
                if (plan is not null && !isOutdated && !_isClosed)
                {
                    await CreateAsync(requested, plan);
                }
            }
        }
        catch (Exception error)
        {
            _designer.Fail(ErrorText.For(error));
        }
    }

    /// <summary>Checks what the statements need.</summary>
    /// <returns>What is missing, or null.</returns>
    private string? Check()
    {
        var table = _designer.Design.Current;
        if (table.Item.Name.Length == 0)
        {
            _ = _name.Focus();
            return "Enter a name for the table.";
        }

        return DesignEdits.WithoutBlanks(table).Columns.Count == 0 ? "Add at least one column." : null;
    }

    /// <summary>Writes the statements.</summary>
    /// <param name="requested">Requested table.</param>
    /// <returns>The statements, or null when they could not be written.</returns>
    private async Task<DesignPlan?> PlanAsync(TableModel requested)
    {
        _designer.Fail(null);
        var (_, plan) = await _shell.Work.RunAsync($"Checking {requested.Item.Name}", token => DesignPlan.CreateAsync(Session, null, requested, token));
        return plan;
    }

    /// <summary>Shows the statements and creates the table.</summary>
    /// <param name="requested">Requested table.</param>
    /// <param name="plan">Its statements.</param>
    /// <returns>Completion of the work.</returns>
    private async Task CreateAsync(TableModel requested, DesignPlan plan)
    {
        if (plan.Problem is { } problem)
        {
            _designer.Fail(problem);
            return;
        }

        var name = requested.Item.Name;
        var copy = _template is not null && _copy.IsChecked == true ? RowCopy.Write(Session.Dialect, _template, requested) : null;
        List<DesignStep> steps = copy is null ? [.. plan.Steps] : [.. plan.Steps, copy];
        if (!await DesignReview.ShowAsync(_shell, new(Session, $"Create table {name}?", "Create table", steps)))
        {
            return;
        }

        _isDone = true;
        _ = await _shell.Pages.CloseAsync(this);
        await _shell.RefreshAsync(Session);
        _ = _shell.OpenTable(Session, requested.Item);
        _shell.Work.Report($"Created {name}.");
    }
}
