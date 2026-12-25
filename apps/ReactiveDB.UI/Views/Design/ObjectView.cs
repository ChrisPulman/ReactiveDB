// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Shows the facts and the definition of an entry, and the rows that it returned.</summary>
internal sealed class ObjectView : UserControl, IDisposable
{
    /// <summary>Space between the parts.</summary>
    private const double PartGap = 16;

    /// <summary>Height of the rows.</summary>
    private const double ResultHeight = 280;

    /// <summary>Most height of the definition. A longer one scrolls.</summary>
    private const double DefinitionHeight = 420;

    /// <summary>Longest label.</summary>
    private const double LabelWidth = 180;

    /// <summary>Buttons for the entry.</summary>
    private readonly WrapPanel _actions = new();

    /// <summary>Labels and values.</summary>
    private readonly Grid _facts = new() { ColumnDefinitions = new("Auto,*"), ColumnSpacing = PartGap };

    /// <summary>Remark about the entry.</summary>
    private readonly TextBlock _note = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Summary of the latest result.</summary>
    private readonly TextBlock _summary = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Shows rows.</summary>
    private readonly GridPanel _grid;

    /// <summary>Rows of the latest result.</summary>
    private readonly RowList _rows = new();

    /// <summary>Initializes a new instance of the <see cref="ObjectView"/> class.</summary>
    /// <param name="definition">Shows the definition.</param>
    /// <param name="report">Shows what happened.</param>
    private ObjectView(DefinitionView definition, Action<string> report)
    {
        Definition = definition;
        definition.MaxHeight = DefinitionHeight;
        _grid = GridPanel.Create(report);
        _grid.Height = ResultHeight;
        _grid.IsVisible = false;
        _summary.IsVisible = false;
        AutomationProperties.SetLiveSetting(_summary, AutomationLiveSetting.Polite);
    }

    /// <summary>Gets the part with the definition.</summary>
    internal DefinitionView Definition { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        _grid.Dispose();
        _rows.Dispose();
    }

    /// <summary>Creates the view.</summary>
    /// <param name="definition">Shows the definition.</param>
    /// <param name="report">Shows what happened.</param>
    /// <returns>The view.</returns>
    internal static ObjectView Create(DefinitionView definition, Action<string> report)
    {
        var view = new ObjectView(definition, report);
        var content = new StackPanel { Spacing = PartGap, Margin = new(PartGap) };
        content.Children.AddRange([view._actions, view._facts, view._note, definition, view._summary, view._grid]);
        view.Content = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        return view;
    }

    /// <summary>Shows an entry.</summary>
    /// <param name="details">Facts and definition.</param>
    /// <param name="actions">Buttons for the entry.</param>
    internal void Show(ObjectDetails details, IReadOnlyList<Button> actions)
    {
        const double gap = 8;
        const double lineGap = 4;
        _actions.Children.Clear();
        foreach (var action in actions)
        {
            action.Margin = new(0, 0, gap, lineGap);
            _actions.Children.Add(action);
        }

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

        _note.Text = details.Note;
        _note.IsVisible = details.Note.Length != 0;
        Definition.IsVisible = details.Definition is not null;
        Definition.Text = details.Definition ?? string.Empty;
    }

    /// <summary>Shows the rows of a result.</summary>
    /// <param name="result">Rows.</param>
    internal void ShowResult(ScriptRows result)
    {
        var count = result.IsComplete ? Counts.Of(result.Rows.Length, "row") : $"The first {Counts.Of(result.Rows.Length, "row")}. Open the call in the editor to read all of them";
        var summary = result.Columns.Length == 0 ? "It ran and returned no rows." : $"{count}.";
        _summary.Text = $"{summary} {result.Message}".TrimEnd();
        _summary.IsVisible = true;
        _rows.Replace(result.Columns, result.Rows);
        _grid.IsVisible = result.Columns.Length != 0;
        _grid.Grid.Show(_rows);
        UpdateLayout();
        Control end = _grid.IsVisible ? _grid : _summary;
        end.BringIntoView();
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
