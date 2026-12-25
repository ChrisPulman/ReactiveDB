// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>Chooses one of many columns. A click lists all of them, and typed text lists those that contain it.</summary>
internal sealed class ColumnBox : UserControl
{
    /// <summary>Width of the names.</summary>
    private const double NameWidth = 190;

    /// <summary>Largest height of the list.</summary>
    private const double ListHeight = 320;

    /// <summary>Name of the text input in the template.</summary>
    private const string TextPart = "PART_TextBox";

    /// <summary>Text with its list.</summary>
    private readonly AutoCompleteBox _box = new()
    {
        Width = NameWidth,
        MaxDropDownHeight = ListHeight,
        MinimumPrefixLength = 0,
        MinimumPopulateDelay = TimeSpan.Zero,
        FilterMode = AutoCompleteFilterMode.Custom,
        VerticalAlignment = VerticalAlignment.Stretch,
    };

    /// <summary>Called with the position of the column, or -1 while the name is incomplete.</summary>
    private readonly Action<int> _changed;

    /// <summary>Column names in the order of the table.</summary>
    private List<string> _names;

    /// <summary>Input inside of the box.</summary>
    private TextBox? _text;

    /// <summary>Initializes a new instance of the <see cref="ColumnBox"/> class.</summary>
    /// <param name="names">Column names in the order of the table.</param>
    /// <param name="changed">Called with the position of the column, or -1 while the name is incomplete.</param>
    private ColumnBox(List<string> names, Action<int> changed)
    {
        _names = names;
        _changed = changed;
    }

    /// <summary>Gets the typed name.</summary>
    internal string Text => _box.Text ?? string.Empty;

    /// <summary>Gets the control that takes the keyboard.</summary>
    internal Control Editor => _box;

    /// <summary>Creates the control.</summary>
    /// <param name="names">Column names in the order of the table.</param>
    /// <param name="column">Position of the first choice.</param>
    /// <param name="changed">Called with the position of the column, or -1 while the name is incomplete.</param>
    /// <returns>The control.</returns>
    internal static ColumnBox Create(List<string> names, int column, Action<int> changed)
    {
        var chooser = new ColumnBox(names, changed);
        var box = chooser._box;
        AutomationProperties.SetName(box, "Column");
        box.ItemFilter = chooser.Matches;
        box.ItemsSource = names;
        box.Text = names[column];
        box.TextChanged += (_, _) => chooser.OnTextChanged();
        box.TemplateApplied += (_, e) => chooser.OnTemplate(e);
        box.AddHandler(PointerReleasedEvent, chooser.OnReleased, RoutingStrategies.Bubble, true);
        box.AddHandler(KeyDownEvent, chooser.OnFirstKey, RoutingStrategies.Tunnel);
        box.LostFocus += (_, _) => chooser.Complete();
        var open = Build.IconAction(Icons.Expanded, "List the columns (Down)", chooser.Open);
        open.IsTabStop = false;
        chooser.Content = Build.Row(box, open);
        return chooser;
    }

    /// <summary>Offers other names. The typed name stays.</summary>
    /// <param name="names">Column names in the order of the table.</param>
    internal void Offer(List<string> names)
    {
        _names = names;
        _box.ItemsSource = names;
    }

    /// <summary>Lists the columns after a click on the name.</summary>
    /// <param name="sender">Box.</param>
    /// <param name="e">Pointer details.</param>
    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton is MouseButton.Left && _text is { } text && text.IsPointerOver)
        {
            Open();
        }
    }

    /// <summary>Takes the listed column with Enter, before the list closes.</summary>
    /// <param name="sender">Box.</param>
    /// <param name="e">Key details.</param>
    private void OnFirstKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter || _box is not { IsDropDownOpen: true, SelectedItem: null })
        {
            return;
        }

        Complete();
        _box.IsDropDownOpen = false;
        e.Handled = true;
    }

    /// <summary>Completes a part of a name: to the column with that name in other letters, to the first column that starts with it, or else to the first that contains it.</summary>
    private void Complete()
    {
        var typed = Text.Trim();
        if (typed.Length == 0 || _names.Contains(typed))
        {
            return;
        }

        var name = _names.Find(name => name.Equals(typed, StringComparison.CurrentCultureIgnoreCase))
            ?? _names.Find(name => name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase))
            ?? _names.Find(name => name.Contains(typed, StringComparison.CurrentCultureIgnoreCase));
        if (name is not null)
        {
            _box.Text = name;
        }
    }

    /// <summary>Finds the input inside of the box.</summary>
    /// <param name="e">Template details.</param>
    private void OnTemplate(TemplateAppliedEventArgs e)
    {
        _text = e.NameScope.Find<TextBox>(TextPart);
        _ = _text?.VerticalContentAlignment = VerticalAlignment.Center;
    }

    /// <summary>Lists every column and selects the name, so that typing replaces it.</summary>
    private void Open()
    {
        _ = _box.Focus();
        _text?.SelectAll();
        _box.IsDropDownOpen = true;
    }

    /// <summary>Tells the owner about the column.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void OnTextChanged() => _changed(_names.IndexOf(Text));

    /// <summary>Reports whether a column is listed. A complete name lists all of them, because it is where the user starts.</summary>
    /// <param name="search">Typed text.</param>
    /// <param name="item">Column name.</param>
    /// <returns>Whether it is listed.</returns>
    private bool Matches(string? search, object? item) =>
        string.IsNullOrEmpty(search) || _names.Contains(search) || (item is string name && name.Contains(search, StringComparison.CurrentCultureIgnoreCase));
}
