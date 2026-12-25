// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Model;

/// <summary>Opens and fills dialogs like a user.</summary>
internal static class FormProbe
{
    /// <summary>Opens the dialog of a command for the only source.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="command">Command.</param>
    /// <param name="item">Entry, or null for the whole source.</param>
    /// <returns>Completion of the dialog.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task Open(MainView view, string command, CatalogItem? item = null) =>
        view.Shell.Commands.RunAsync(command, new(view.Shell, view.Shell.Sources.Items[0], item, null));

    /// <summary>Checks that everything in the dialog fits.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task CheckAsync(MainView view) =>
        await Assert.That(string.Join('\n', LayoutCheck.Problems(Interface.Find<DialogLayer>(view)))).IsEmpty();

    /// <summary>Finds a visible control of the dialog.</summary>
    /// <typeparam name="T">Type of the control.</typeparam>
    /// <param name="view">Main view.</param>
    /// <param name="name">Accessible name.</param>
    /// <returns>The control.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static T Find<T>(MainView view, string name)
        where T : Control => Interface.Find<T>(view.Shell.Dialogs, control => NameOf(control) == name && control.IsEffectivelyVisible);

    /// <summary>Enters text into a field when it is visible.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Label of the field.</param>
    /// <param name="text">Text.</param>
    /// <returns>Completion of the input.</returns>
    internal static async Task SetAsync(MainView view, string name, string text)
    {
        TextBox? box = null;
        await Interface.UntilAsync(() =>
        {
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Shell.Dialogs))
            {
                box = visual is TextBox { IsEffectivelyVisible: true } found && NameOf(found) == name ? found : box;
            }

            return box is not null;
        });
        box!.Text = text;
    }

    /// <summary>Returns the accessible name of a control.</summary>
    /// <param name="control">Control.</param>
    /// <returns>The name.</returns>
    internal static string? NameOf(Control? control) => control is null ? null : AutomationProperties.GetName(control) ?? (control as ContentControl)?.Content as string;
}
