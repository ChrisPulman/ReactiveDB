// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.State.Tables;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>Shows the conditions of a table as chips, and the form that adds or changes one.</summary>
internal sealed class FilterBar : UserControl
{
    /// <summary>Widest chip.</summary>
    private const double ChipWidth = 420;

    /// <summary>Corner of a chip.</summary>
    private const double ChipCorner = 4;

    /// <summary>Space inside a chip.</summary>
    private static readonly Thickness ChipPadding = new(8, 3);

    /// <summary>Space around the bar.</summary>
    private static readonly Thickness BarMargin = new(8, 0, 8, 6);

    /// <summary>Applies changed conditions.</summary>
    private readonly Action<IReadOnlyList<FilterCondition>> _apply;

    /// <summary>Checks a condition with the source.</summary>
    private readonly Func<FilterCondition, string?> _check;

    /// <summary>Returns the keyboard to the rows.</summary>
    private readonly Action _leave;

    /// <summary>Chips of the conditions.</summary>
    private readonly WrapPanel _chips = new() { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>Holds the form while a condition is edited.</summary>
    private readonly ContentControl _form = new() { IsVisible = false, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };

    /// <summary>Rows with the conditions, or null before they are loaded.</summary>
    private TableRows? _rows;

    /// <summary>Displayed conditions.</summary>
    private IReadOnlyList<FilterCondition> _conditions = [];

    /// <summary>Texts on the chips of the conditions.</summary>
    private string[] _texts = [];

    /// <summary>Condition that the form changes, or null while it is closed or adds a new one.</summary>
    private FilterCondition? _changing;

    /// <summary>Control that had the keyboard before the form opened, or null.</summary>
    private InputElement? _opener;

    /// <summary>Initializes a new instance of the <see cref="FilterBar"/> class.</summary>
    /// <param name="apply">Applies changed conditions.</param>
    /// <param name="check">Checks a condition with the source and returns what is wrong, or null.</param>
    /// <param name="leave">Returns the keyboard to the rows.</param>
    private FilterBar(Action<IReadOnlyList<FilterCondition>> apply, Func<FilterCondition, string?> check, Action leave)
    {
        _apply = apply;
        _check = check;
        _leave = leave;
    }

    /// <summary>Creates an empty bar, which takes no space.</summary>
    /// <param name="apply">Applies changed conditions.</param>
    /// <param name="check">Checks a condition with the source and returns what is wrong, or null.</param>
    /// <param name="leave">Returns the keyboard to the rows.</param>
    /// <returns>The bar.</returns>
    internal static FilterBar Create(Action<IReadOnlyList<FilterCondition>> apply, Func<FilterCondition, string?> check, Action leave)
    {
        var bar = new FilterBar(apply, check, leave) { IsVisible = false, Margin = BarMargin };
        AutomationProperties.SetName(bar, "Filters");
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange([bar._chips, bar._form]);
        bar.Content = layout;
        return bar;
    }

    /// <summary>Shows the conditions of a table.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="conditions">Conditions.</param>
    internal void Show(TableRows rows, IReadOnlyList<FilterCondition> conditions)
    {
        if (_changing is not null && IndexOf(conditions, _changing) < 0)
        {
            // The condition in the form was removed elsewhere.
            CloseForm();
        }

        if (!ReferenceEquals(rows, _rows) && _form.Content is FilterForm form)
        {
            form.Use(rows);
        }

        // Chips that look the same stay when the table was opened again, so that the user can go on with the pressed or focused one.
        var texts = TextsOf(rows, conditions);
        var isSame = HaveSame(_conditions, conditions) && texts.AsSpan().SequenceEqual(_texts);
        (_rows, _conditions, _texts) = (rows, conditions, texts);
        if (!isSame)
        {
            ShowChips();
        }

        IsVisible = _chips.IsVisible || _form.IsVisible;
    }

    /// <summary>Opens the form for a new condition.</summary>
    /// <param name="column">First column.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Open(int column) => Open(column, null);

    /// <summary>Finds a condition.</summary>
    /// <param name="conditions">Conditions.</param>
    /// <param name="condition">The same instance, or null.</param>
    /// <returns>Its position, or -1.</returns>
    private static int IndexOf(IReadOnlyList<FilterCondition> conditions, FilterCondition? condition)
    {
        for (var index = 0; index < conditions.Count; index++)
        {
            if (ReferenceEquals(conditions[index], condition))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Tells whether the same conditions are shown, so that their chips can stay.</summary>
    /// <param name="left">First conditions.</param>
    /// <param name="right">Second conditions.</param>
    /// <returns>Whether both lists have the same instances.</returns>
    private static bool HaveSame(IReadOnlyList<FilterCondition> left, IReadOnlyList<FilterCondition> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (!ReferenceEquals(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Describes conditions.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="conditions">Conditions.</param>
    /// <returns>A text for each of them.</returns>
    private static string[] TextsOf(TableRows rows, IReadOnlyList<FilterCondition> conditions)
    {
        var texts = new string[conditions.Count];
        for (var index = 0; index < texts.Length; index++)
        {
            var condition = conditions[index];
            var column = rows.IndexOf(condition.Column.Name);
            texts[index] = column < 0 ? $"{condition.Column.Name} no longer exists" : FilterText.Describe(condition, rows.Format(column));
        }

        return texts;
    }

    /// <summary>Creates the chips of the conditions. The keyboard stays at the same chip, or at the nearest one.</summary>
    private void ShowChips()
    {
        var place = NamedPlace.Of(_chips);
        _chips.Children.Clear();
        for (var index = 0; index < _conditions.Count; index++)
        {
            _chips.Children.Add(CreateChip(index, _conditions[index], _texts[index]));
        }

        if (_conditions.Count > 1)
        {
            _chips.Children.Add(Build.Action("Clear all", "Remove every condition", () => Apply([])));
        }

        _chips.IsVisible = _conditions.Count != 0;
        if (place is null)
        {
            return;
        }

        UpdateLayout();
        if (!place.Return())
        {
            _leave();
        }
    }

    /// <summary>Opens the form.</summary>
    /// <param name="column">First column.</param>
    /// <param name="changing">Condition to change, or null for a new one.</param>
    private void Open(int column, FilterCondition? changing)
    {
        if (_rows is not { } rows || column < 0)
        {
            return;
        }

        var form = FilterForm.Create(rows, column, changing, _check, Accept, Cancel);
        _opener = _form.IsVisible ? _opener : FocusFinder.Current(this);
        _changing = changing;
        _form.Content = form;
        _form.IsVisible = true;
        IsVisible = true;

        // The form joins the visual tree during layout, and only then can it take the keyboard.
        UpdateLayout();
        form.FocusValue();
    }

    /// <summary>Creates a chip.</summary>
    /// <param name="index">Position of the condition.</param>
    /// <param name="condition">Condition.</param>
    /// <param name="text">Its text.</param>
    /// <returns>The chip.</returns>
    private Border CreateChip(int index, FilterCondition condition, string text)
    {
        // The column can have another position when the button is pressed.
        var edit = Build.TipAbove(Build.Action(text, $"{text}\nChange this condition. Press Delete to remove it.", () => Open(_rows!.IndexOf(condition.Column.Name), condition)));
        edit.Content = Build.Label(text);
        edit.MaxWidth = ChipWidth;
        edit.Padding = ChipPadding;
        edit.Background = Avalonia.Media.Brushes.Transparent;
        edit.BorderThickness = default;
        AutomationProperties.SetName(edit, text);
        edit.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Delete or Key.Back)
            {
                Remove(index);
                e.Handled = true;
            }
        };
        var remove = Build.IconAction(Icons.Close, $"Remove the condition {text}", () => Remove(index));
        var chip = new Border { CornerRadius = new(ChipCorner), BorderThickness = new(1), Child = new DockPanel { Children = { Build.Docked(remove, Dock.Right), edit } } };
        _ = Build.Paint(chip, Border.BackgroundProperty, Palette.Selection);
        return Build.Paint(chip, Border.BorderBrushProperty, Palette.Border);
    }

    /// <summary>Removes a condition and moves the keyboard to its neighbor.</summary>
    /// <param name="index">Position.</param>
    private void Remove(int index)
    {
        var conditions = new List<FilterCondition>(_conditions);
        conditions.RemoveAt(index);
        CloseForm();
        Apply(conditions);
        if (conditions.Count == 0)
        {
            _leave();
            return;
        }

        UpdateLayout();
        _ = FocusFinder.Focus(_chips.Children[Math.Min(index, conditions.Count - 1)]);
    }

    /// <summary>Adds a condition, or replaces the one that was opened.</summary>
    /// <param name="condition">Condition.</param>
    private void Accept(FilterCondition condition)
    {
        var conditions = new List<FilterCondition>(_conditions);
        var index = IndexOf(conditions, _changing);
        if (index < 0)
        {
            conditions.Add(condition);
        }
        else
        {
            conditions[index] = condition;
        }

        Close();
        Apply(conditions);
    }

    /// <summary>Applies other conditions. The owner shows them.</summary>
    /// <param name="conditions">Conditions.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Apply(IReadOnlyList<FilterCondition> conditions) => _apply(conditions);

    /// <summary>Closes the form without a change and returns the keyboard to where it was: the condition, a button or the rows.</summary>
    private void Cancel()
    {
        var (index, opener) = (IndexOf(_conditions, _changing), _opener);
        CloseForm();
        var place = index < 0 ? opener : _chips.Children[index].FindDescendantOfType<Button>(false, static button => button.Content is TextBlock);
        if (place is not { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } || !place.Focus(NavigationMethod.Tab))
        {
            _leave();
        }
    }

    /// <summary>Closes the form and returns the keyboard to the rows.</summary>
    private void Close()
    {
        CloseForm();
        _leave();
    }

    /// <summary>Removes the form.</summary>
    private void CloseForm()
    {
        _changing = null;
        _opener = null;
        _form.Content = null;
        _form.IsVisible = false;
        IsVisible = _chips.IsVisible;
    }
}
