// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Shows the facts and the definition of an entry, and the rows that it returned.</summary>
internal sealed class ObjectView : UserControl, IDisposable
{
    /// <summary>Space between the parts.</summary>
    private const double PartGap = 16;

    /// <summary>Most height of the definition. A longer one scrolls.</summary>
    private const double DefinitionHeight = 420;

    /// <summary>Longest label.</summary>
    private const double LabelWidth = 180;

    /// <summary>Buttons for the entry.</summary>
    private readonly WrapPanel _actions = new();

    /// <summary>Labels and values.</summary>
    private readonly Grid _facts = new() { ColumnDefinitions = new("Auto,*"), ColumnSpacing = PartGap };

    /// <summary>Creates the buttons again after a read.</summary>
    private readonly Rebuilder _newActions;

    /// <summary>Creates the values again after a read.</summary>
    private readonly Rebuilder _newFacts;

    /// <summary>Remark about the entry.</summary>
    private readonly TextBlock _note = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Results of the latest run.</summary>
    private readonly StackPanel _results = new() { Spacing = PartGap };

    /// <summary>Shows what happened.</summary>
    private readonly Action<string> _report;

    /// <summary>Initializes a new instance of the <see cref="ObjectView"/> class.</summary>
    /// <param name="definition">Shows the definition.</param>
    /// <param name="report">Shows what happened.</param>
    private ObjectView(DefinitionView definition, Action<string> report)
    {
        Definition = definition;
        definition.MaxHeight = DefinitionHeight;
        _report = report;
        _newActions = Rebuilder.Create(_actions, Leave);
        _newFacts = Rebuilder.Create(_facts, Leave);
    }

    /// <summary>Gets the part with the definition.</summary>
    internal DefinitionView Definition { get; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => RemoveResults();

    /// <summary>Creates the view.</summary>
    /// <param name="definition">Shows the definition.</param>
    /// <param name="report">Shows what happened.</param>
    /// <returns>The view.</returns>
    internal static ObjectView Create(DefinitionView definition, Action<string> report)
    {
        var view = new ObjectView(definition, report);
        var content = new StackPanel { Spacing = PartGap, Margin = new(PartGap) };
        content.Children.AddRange([view._actions, view._facts, view._note, definition, view._results]);
        view.Content = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        return view;
    }

    /// <summary>Shows an entry.</summary>
    /// <param name="details">Facts and definition.</param>
    /// <param name="actions">Buttons for the entry.</param>
    internal void Show(ObjectDetails details, IReadOnlyList<Button> actions)
    {
        _newActions.Run(() => ShowActions(actions));
        _newFacts.Run(() => ShowFacts(details));
        _note.Text = details.Note;
        _note.IsVisible = details.Note.Length != 0;
        Definition.IsVisible = details.Definition is not null;
        Definition.Text = details.Definition ?? string.Empty;
    }

    /// <summary>Shows the results of a run one below the other.</summary>
    /// <param name="results">Results.</param>
    internal void ShowResults(IReadOnlyList<ScriptRows> results)
    {
        RemoveResults();
        foreach (var result in results)
        {
            _results.Children.Add(RowsView.Create(result, _report));
        }

        UpdateLayout();
        _results.Children[0].BringIntoView();
    }

    /// <summary>Gives the keyboard to the first control of the page, because the one that had it is gone.</summary>
    private void Leave() => _ = FocusFinder.Focus(this);

    /// <summary>Shows the buttons.</summary>
    /// <param name="actions">Buttons for the entry.</param>
    private void ShowActions(IReadOnlyList<Button> actions)
    {
        const double gap = 8;
        const double lineGap = 4;
        _actions.Children.Clear();
        foreach (var action in actions)
        {
            action.Margin = new(0, 0, gap, lineGap);
            _actions.Children.Add(action);
        }
    }

    /// <summary>Shows the labelled values.</summary>
    /// <param name="details">Facts and users.</param>
    private void ShowFacts(ObjectDetails details)
    {
        _facts.Children.Clear();
        _facts.RowDefinitions.Clear();
        foreach (var (label, value) in details.Facts)
        {
            AddFact(label, value);
        }

        if (details.Users.Count != 0)
        {
            AddFact("Used by", Dependents.List(details.Users));
        }
    }

    /// <summary>Removes the results of an earlier run.</summary>
    private void RemoveResults()
    {
        foreach (var child in _results.Children)
        {
            (child as RowsView)?.Dispose();
        }

        _results.Children.Clear();
    }

    /// <summary>Adds a labelled value.</summary>
    /// <param name="label">Label.</param>
    /// <param name="value">Value.</param>
    private void AddFact(string label, string value)
    {
        var row = _facts.RowDefinitions.Count;
        _facts.RowDefinitions.Add(new(GridLength.Auto));
        var name = Build.Text(label, Palette.Muted);
        name.MaxWidth = LabelWidth;
        name.TextWrapping = TextWrapping.Wrap;
        var text = new SelectableTextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
        _ = Build.Paint(text, TextBlock.ForegroundProperty, Palette.Text);
        AutomationProperties.SetName(text, $"{label}: {value}");
        _facts.Children.Add(Build.Placed(name, row, 0));
        _facts.Children.Add(Build.Placed(text, row, 1));
    }
}
