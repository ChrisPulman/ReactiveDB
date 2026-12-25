// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace ReactiveDB.UI.Views;

/// <summary>Moves the keyboard between parts of the window.</summary>
internal static class FocusFinder
{
    /// <summary>Gets the control that has the keyboard.</summary>
    /// <param name="visual">Any control of the window.</param>
    /// <returns>The focused control, or null.</returns>
    internal static InputElement? Current(Visual visual) => TopLevel.GetTopLevel(visual)?.FocusManager?.GetFocusedElement() as InputElement;

    /// <summary>Reports whether the keyboard is inside a control.</summary>
    /// <param name="root">Control.</param>
    /// <returns>Whether it, a descendant or an open list of a descendant has the keyboard.</returns>
    internal static bool IsWithin(Visual root) =>
        Current(root) is { } focused && (ReferenceEquals(focused, root) || root.IsVisualAncestorOf(focused) || root.IsLogicalAncestorOf(focused));

    /// <summary>Moves the keyboard to a control, or to its first descendant that accepts it.</summary>
    /// <param name="root">Control.</param>
    /// <returns>Whether the keyboard moved.</returns>
    internal static bool Focus(Visual root) => First(root)?.Focus(NavigationMethod.Tab) is true;

    /// <summary>Moves the keyboard to the first control that a person can change or press. Text that can only be copied is not one of them.</summary>
    /// <param name="root">Control.</param>
    /// <returns>Whether the keyboard moved.</returns>
    internal static bool FocusInput(Visual root)
    {
        foreach (var visual in root.GetSelfAndVisualDescendants())
        {
            if (visual is InputElement input and not SelectableTextBlock && Accepts(input))
            {
                return input.Focus(NavigationMethod.Tab);
            }
        }

        return false;
    }

    /// <summary>Finds the first control that accepts the keyboard.</summary>
    /// <param name="root">Search root, which is included.</param>
    /// <returns>The control, or null.</returns>
    internal static InputElement? First(Visual root)
    {
        if (root is InputElement input && Accepts(input))
        {
            return input;
        }

        foreach (var visual in root.GetVisualDescendants())
        {
            if (visual is InputElement descendant && Accepts(descendant))
            {
                return descendant;
            }
        }

        return null;
    }

    /// <summary>Reports whether a control can receive the keyboard now.</summary>
    /// <param name="input">Control.</param>
    /// <returns>Whether it is a visible, enabled tab stop.</returns>
    internal static bool Accepts(InputElement input) =>
        input is { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } && KeyboardNavigation.GetIsTabStop(input) && input.IsAttachedToVisualTree();
}
