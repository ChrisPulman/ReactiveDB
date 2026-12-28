// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Transfer;

/// <summary>Fills in dialogs with real key presses.</summary>
internal static class FormKeys
{
    /// <summary>Replaces the text of a field.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Accessible name of the field.</param>
    /// <param name="text">New text.</param>
    internal static void Enter(MainView view, string name, string text)
    {
        var field = Interface.Find<TextBox>(view.Shell.Dialogs, box => AutomationProperties.GetName(box.TemplatedParent as ComboBox ?? (Control)box) == name && box.IsEffectivelyVisible);
        Interface.Enter(field, text);
    }

    /// <summary>Selects a choice by typing the start of its text.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Accessible name of the field.</param>
    /// <param name="text">Start of the choice.</param>
    /// <exception cref="InvalidOperationException">No choice starts with the text.</exception>
    internal static void Choose(MainView view, string name, string text)
    {
        var field = Interface.Find<ComboBox>(view.Shell.Dialogs, box => AutomationProperties.GetName(box) == name && box.IsEffectivelyVisible);
        Interface.Focus(field);
        while (field.SelectedIndex > 0)
        {
            Interface.Press(view, PhysicalKey.ArrowUp);
        }

        for (var step = 1; step < field.ItemCount && field.SelectedItem?.ToString()?.StartsWith(text, StringComparison.Ordinal) is not true; step++)
        {
            Interface.Press(view, PhysicalKey.ArrowDown);
        }

        if (field.SelectedItem?.ToString()?.StartsWith(text, StringComparison.Ordinal) is not true)
        {
            throw new InvalidOperationException($"'{name}' does not offer '{text}'. '{field.SelectedItem}' is chosen.");
        }
    }

    /// <summary>Changes a check box with the space bar.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Text of the check box.</param>
    /// <exception cref="InvalidOperationException">The check box did not change.</exception>
    internal static void Toggle(MainView view, string name)
    {
        var field = Interface.Find<CheckBox>(view.Shell.Dialogs, box => (AutomationProperties.GetName(box) ?? box.Content as string) == name && box.IsEffectivelyVisible);
        Interface.Focus(field);
        var before = field.IsChecked;
        Interface.Press(view, PhysicalKey.Space);
        if (field.IsChecked == before)
        {
            throw new InvalidOperationException($"'{name}' did not change with the space bar.");
        }
    }

    /// <summary>Waits for a dialog and presses the keys that usually answer it. They must not do that when the user was typing before the dialog has appeared.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="text">Part of its text.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task StaysAsync(MainView view, string text)
    {
        await Interface.UntilAsync(() => Shows(view, text), text);
        foreach (var key in (PhysicalKey[])[PhysicalKey.Enter, PhysicalKey.Space])
        {
            // A second key could show the dialog again that the first one has closed.
            Interface.Press(view, key);
            await Assert.That(Shows(view, text)).IsTrue();
        }
    }

    /// <summary>Reports whether a dialog shows a text.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="text">Part of the text.</param>
    /// <returns>Whether it is visible.</returns>
    internal static bool Shows(MainView view, string text)
    {
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Shell.Dialogs))
        {
            // Access keys double the underscores of a name.
            if (visual is TextBlock { IsEffectivelyVisible: true } block && block.Text?.Replace("__", "_", StringComparison.Ordinal).Contains(text, StringComparison.Ordinal) is true)
            {
                return true;
            }
        }

        return false;
    }
}
