// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using ReactiveDB.UI.State.Tables;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>Shows rows that were changed at two places, with the original, own and current values, and asks which ones to keep.</summary>
internal sealed class ConflictView : UserControl
{
    /// <summary>Largest height of the values.</summary>
    private const double ListHeight = 260;

    /// <summary>Space between two rows.</summary>
    private const double LineGap = 3;

    /// <summary>Number of columns.</summary>
    private const int Parts = 4;

    /// <summary>Position of the original value.</summary>
    private const int OriginalPart = 1;

    /// <summary>Position of the own value.</summary>
    private const int MinePart = 2;

    /// <summary>Position of the stored value.</summary>
    private const int CurrentPart = 3;

    /// <summary>Rows that differ.</summary>
    private readonly IReadOnlyList<ConflictItem> _items;

    /// <summary>Whether the own values win, for each row.</summary>
    private readonly bool[] _keepsMine;

    /// <summary>Position and name of the row.</summary>
    private readonly TextBlock _title = Build.Text(string.Empty);

    /// <summary>What happened to the row.</summary>
    private readonly TextBlock _explanation = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Values that differ.</summary>
    private readonly ItemsControl _fields = new()
    {
        ItemsPanel = new FuncTemplate<Panel?>(static () => new VirtualizingStackPanel()),

        // Lines that are being reused have no field for a moment.
        ItemTemplate = new FuncDataTemplate<ConflictField>(static (field, _) => field is null ? new Panel() : CreateLine(field)),
    };

    /// <summary>Keeps the own values.</summary>
    private readonly RadioButton _mine;

    /// <summary>Keeps the stored values.</summary>
    private readonly RadioButton _current;

    /// <summary>Names of the choices for ordinary changes.</summary>
    private readonly ConflictWords _words;

    /// <summary>Displayed row.</summary>
    private int _index;

    /// <summary>Whether the choice is being changed by this view.</summary>
    private bool _isUpdating;

    /// <summary>Initializes a new instance of the <see cref="ConflictView"/> class.</summary>
    /// <param name="items">Rows.</param>
    /// <param name="words">Names of the choices and versions.</param>
    private ConflictView(IReadOnlyList<ConflictItem> items, ConflictWords words)
    {
        _items = items;
        _words = words;
        _keepsMine = new bool[items.Count];
        _mine = new() { GroupName = nameof(ConflictView) };
        _current = new() { GroupName = nameof(ConflictView), IsChecked = true };
    }

    /// <summary>Gets for each row whether the own values win.</summary>
    internal IReadOnlyList<bool> KeepsMine => _keepsMine;

    /// <summary>Creates the view.</summary>
    /// <param name="items">Rows, at least one.</param>
    /// <param name="words">Names of the choices and versions.</param>
    /// <param name="chooses">Whether each row has a choice of its own. Otherwise one choice is made for all of them.</param>
    /// <returns>The view.</returns>
    internal static ConflictView Create(IReadOnlyList<ConflictItem> items, ConflictWords words, bool chooses)
    {
        var view = new ConflictView(items, words);
        AutomationProperties.SetName(view._fields, "Values of the row");
        AutomationProperties.SetLiveSetting(view._title, AutomationLiveSetting.Polite);
        var all = new CheckBox { Content = Build.Text("Use this choice for every row"), IsChecked = !chooses, IsVisible = chooses && items.Count > 1 };
        AutomationProperties.SetName(all, "Use this choice for every row");
        view._mine.IsCheckedChanged += (_, _) => view.Choose(all.IsChecked is true);
        all.IsCheckedChanged += (_, _) => view.Choose(all.IsChecked is true);
        view._mine.KeyDown += (_, e) => Switch(view._current, e);
        view._current.KeyDown += (_, e) => Switch(view._mine, e);
        var heading = new DockPanel { HorizontalSpacing = Build.Gap };
        var steps = Build.Row(
            Build.IconAction(Icons.Up, "Previous row", () => view.Move(-1)),
            Build.IconAction(Icons.Down, "Next row", () => view.Move(1)));
        steps.IsVisible = items.Count > 1;
        heading.Children.Add(Build.Docked(steps, Dock.Right));
        heading.Children.Add(view._title);
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange(
        [
            heading,
            view._explanation,
            CreateLine("Column", words.Original, words.Mine, words.Current, true),
            new ScrollViewer { Content = view._fields, MaxHeight = ListHeight, Focusable = false },
            view._current,
            view._mine,
            all,
        ]);
        view.Content = layout;
        view.Show(0);
        return view;
    }

    /// <summary>Moves the keyboard to the present choice.</summary>
    internal void FocusChoice() => _ = (_mine.IsChecked is true ? _mine : _current).Focus();

    /// <summary>Takes the other choice with the arrow keys.</summary>
    /// <param name="other">Choice beside the one that has the keyboard.</param>
    /// <param name="e">Key details.</param>
    private static void Switch(RadioButton other, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down))
        {
            return;
        }

        other.IsChecked = true;
        _ = other.Focus(NavigationMethod.Directional);
        e.Handled = true;
    }

    /// <summary>Names a choice.</summary>
    /// <param name="choice">Choice.</param>
    /// <param name="text">Name.</param>
    private static void Label(RadioButton choice, string text)
    {
        choice.Content = Build.Text(text);
        AutomationProperties.SetName(choice, text);
    }

    /// <summary>Creates the line of a column.</summary>
    /// <param name="field">Values.</param>
    /// <returns>The line.</returns>
    private static Grid CreateLine(ConflictField field)
    {
        var line = CreateLine(field.Name, field.Original, field.Mine, field.Current, false);
        if (field.IsDisputed)
        {
            ((TextBlock)line.Children[MinePart]).FontWeight = FontWeight.SemiBold;
            ((TextBlock)line.Children[CurrentPart]).FontWeight = FontWeight.SemiBold;
        }

        AutomationProperties.SetName(line, $"{field.Name}, original {field.Original}, yours {field.Mine}, current {field.Current}");
        return line;
    }

    /// <summary>Creates a line of four texts.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="original">Original value.</param>
    /// <param name="mine">Own value.</param>
    /// <param name="current">Stored value.</param>
    /// <param name="heading">Whether the texts are names.</param>
    /// <returns>The line.</returns>
    private static Grid CreateLine(string name, string original, string mine, string current, bool heading)
    {
        var line = new Grid { ColumnDefinitions = new("*,*,*,*"), ColumnSpacing = Build.Gap, Margin = new(0, LineGap) };
        var texts = new TextBlock[Parts];
        texts[0] = Build.Label(name, Palette.Muted);
        texts[OriginalPart] = Build.Label(original, heading ? Palette.Muted : Palette.Text);
        texts[MinePart] = Build.Label(mine, heading ? Palette.Muted : Palette.Text);
        texts[CurrentPart] = Build.Label(current, heading ? Palette.Muted : Palette.Text);
        for (var part = 0; part < Parts; part++)
        {
            ToolTip.SetTip(texts[part], texts[part].Text);
            line.Children.Add(Build.Placed(texts[part], 0, part));
        }

        return line;
    }

    /// <summary>Shows another row.</summary>
    /// <param name="distance">Distance from the present one.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Move(int distance) => Show(Math.Clamp(_index + distance, 0, _items.Count - 1));

    /// <summary>Shows a row.</summary>
    /// <param name="index">Position.</param>
    private void Show(int index)
    {
        _index = index;
        var item = _items[index];
        _title.Text = _items.Count == 1 ? item.Title : $"{index + 1:N0} of {_items.Count:N0}: {item.Title}";
        _explanation.Text = item.Explanation;
        _fields.ItemsSource = item.Fields;
        Label(_mine, item.KeepMine ?? _words.KeepMine);
        Label(_current, item.KeepCurrent ?? _words.KeepCurrent);
        _isUpdating = true;
        _mine.IsChecked = _keepsMine[index];
        _current.IsChecked = !_keepsMine[index];
        _isUpdating = false;
    }

    /// <summary>Stores the choice.</summary>
    /// <param name="everywhere">Whether it counts for every row.</param>
    private void Choose(bool everywhere)
    {
        if (_isUpdating)
        {
            return;
        }

        var mine = _mine.IsChecked is true;
        if (everywhere)
        {
            Array.Fill(_keepsMine, mine);
        }

        _keepsMine[_index] = mine;
    }
}
