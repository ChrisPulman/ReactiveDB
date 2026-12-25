// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace ReactiveDB.UI.Views;

/// <summary>Remembers which control of an area has the keyboard, and finds its successor after the controls were created again.</summary>
internal sealed class NamedPlace
{
    /// <summary>State of a control whose keyboard focus is drawn, because the user works with the keyboard.</summary>
    private const string FocusMark = ":focus-visible";

    /// <summary>Area with the controls.</summary>
    private readonly Visual _area;

    /// <summary>Control with the keyboard.</summary>
    private readonly InputElement _control;

    /// <summary>Accessible name of the control, or null.</summary>
    private readonly string? _name;

    /// <summary>Position among the controls that accept the keyboard.</summary>
    private readonly int _index;

    /// <summary>How the keyboard came to the control.</summary>
    private readonly NavigationMethod _method;

    /// <summary>Initializes a new instance of the <see cref="NamedPlace"/> class.</summary>
    /// <param name="area">Area with the controls.</param>
    /// <param name="control">Control with the keyboard.</param>
    private NamedPlace(Visual area, InputElement control)
    {
        _area = area;
        _control = control;
        _name = NameOf(control);
        _index = Math.Max(0, Controls().IndexOf(control));
        _method = control.Classes.Contains(FocusMark) ? NavigationMethod.Tab : NavigationMethod.Unspecified;
    }

    /// <summary>Remembers the place of the keyboard.</summary>
    /// <param name="area">Area with the controls.</param>
    /// <returns>The place, or null when the keyboard is not in the area.</returns>
    internal static NamedPlace? Of(Visual area) =>
        FocusFinder.Current(area) is { } control && (ReferenceEquals(control, area) || area.IsVisualAncestorOf(control)) ? new(area, control) : null;

    /// <summary>Gets the name that a screen reader announces for a control.</summary>
    /// <param name="control">Control.</param>
    /// <returns>The name, or null.</returns>
    internal static string? NameOf(InputElement control) => AutomationProperties.GetName(control) ?? (control as ContentControl)?.Content switch
    {
        string text => text,
        TextBlock text => text.Text,
        _ => null,
    };

    /// <summary>Gives the keyboard back to the same control, else to the one with the same name, else to the nearest one that remains.</summary>
    /// <returns>Whether a control of the area has the keyboard now.</returns>
    internal bool Return()
    {
        if (Of(_area) is { } present && ReferenceEquals(present._control, _control))
        {
            return true;
        }

        var controls = Controls();
        return controls.Count != 0 && controls[Find(controls)].Focus(_method);
    }

    /// <summary>Gives the keyboard to the control with the same name in an area that shows the same content now, or to the area itself.</summary>
    /// <param name="area">Area, such as another row of a list.</param>
    internal void ReturnTo(InputElement area) => _ = (ReferenceEquals(_control, _area) ? area : FindSame(area) ?? area).Focus(_method);

    /// <summary>Finds the control with the same kind and name in another area.</summary>
    /// <param name="area">Area.</param>
    /// <returns>The control, or null.</returns>
    private InputElement? FindSame(InputElement area)
    {
        foreach (var visual in area.GetVisualDescendants())
        {
            if (visual is InputElement control && IsSame(control) && FocusFinder.Accepts(control))
            {
                return control;
            }
        }

        return null;
    }

    /// <summary>Finds the control that takes the place.</summary>
    /// <param name="controls">Controls that accept the keyboard now.</param>
    /// <returns>Its position.</returns>
    private int Find(List<InputElement> controls)
    {
        if (controls.IndexOf(_control) is >= 0 and var same)
        {
            return same;
        }

        var found = -1;
        for (var index = 0; index < controls.Count; index++)
        {
            found = IsSame(controls[index]) && (found < 0 || Math.Abs(index - _index) < Math.Abs(found - _index)) ? index : found;
        }

        return found < 0 ? Math.Min(_index, controls.Count - 1) : found;
    }

    /// <summary>Tells whether a control has the same kind and name.</summary>
    /// <param name="control">Control.</param>
    /// <returns>Whether it can take the place.</returns>
    private bool IsSame(InputElement control) => _name is not null && control.GetType() == _control.GetType() && NameOf(control) == _name;

    /// <summary>Lists the controls that accept the keyboard.</summary>
    /// <returns>The controls in their order.</returns>
    private List<InputElement> Controls()
    {
        var controls = new List<InputElement>();
        foreach (var visual in _area.GetVisualDescendants())
        {
            if (visual is InputElement control && FocusFinder.Accepts(control))
            {
                controls.Add(control);
            }
        }

        return controls;
    }
}
