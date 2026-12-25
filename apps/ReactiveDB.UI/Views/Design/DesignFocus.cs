// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Remembers the line and the control of a table designer that have the keyboard, and gives it to the same control of another line of the same kind.</summary>
internal sealed class DesignFocus
{
    /// <summary>Control with the keyboard.</summary>
    private readonly InputElement _control;

    /// <summary>Position of the control among the controls of its line.</summary>
    private readonly int _index;

    /// <summary>Selected part of a text.</summary>
    private readonly (int Start, int End) _selection;

    /// <summary>Initializes a new instance of the <see cref="DesignFocus"/> class.</summary>
    /// <param name="row">Line with the keyboard.</param>
    /// <param name="control">Control with the keyboard.</param>
    private DesignFocus(IDesignRow row, InputElement control)
    {
        Line = row.Line;
        _control = control;
        _index = Controls((Control)row).IndexOf(control);
        _selection = control is TextBox box ? (box.SelectionStart, box.SelectionEnd) : default;
    }

    /// <summary>Gets the place of the line.</summary>
    internal DesignLine Line { get; }

    /// <summary>Gets a value indicating whether the control still has the keyboard. One that was removed from its line has lost it.</summary>
    internal bool HasKeyboard => _control.IsFocused;

    /// <summary>Remembers the place of the keyboard.</summary>
    /// <param name="list">Lines of the designer.</param>
    /// <returns>The place, or null when the keyboard is not in a line.</returns>
    internal static DesignFocus? Of(ItemsControl list)
    {
        if (FocusFinder.Current(list) is not { } control || !list.IsVisualAncestorOf(control))
        {
            return null;
        }

        foreach (var visual in control.GetSelfAndVisualAncestors())
        {
            if (visual is IDesignRow row)
            {
                return new(row, control);
            }
        }

        return null;
    }

    /// <summary>Gives the keyboard to the same control of another line. A selected text stays selected.</summary>
    /// <param name="row">Line of the same kind.</param>
    /// <returns>Whether the control accepted the keyboard.</returns>
    internal bool MoveTo(Control row)
    {
        var controls = Controls(row);
        if (_index < 0 || _index >= controls.Count || !FocusFinder.Accepts(controls[_index]) || !controls[_index].Focus(NavigationMethod.Tab))
        {
            return false;
        }

        if (controls[_index] is TextBox box)
        {
            (box.SelectionStart, box.SelectionEnd) = _selection;
        }

        return true;
    }

    /// <summary>Lists the controls of a line. Lines of the same kind have the same ones.</summary>
    /// <param name="row">Line.</param>
    /// <returns>The controls in their order.</returns>
    private static List<InputElement> Controls(Control row)
    {
        var controls = new List<InputElement>();
        foreach (var visual in row.GetSelfAndVisualDescendants())
        {
            if (visual is InputElement { Focusable: true } control)
            {
                controls.Add(control);
            }
        }

        return controls;
    }
}
