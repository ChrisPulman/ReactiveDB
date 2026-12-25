// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Asks how to continue when there are several ways.</summary>
internal static class ChoiceDialog
{
    /// <summary>Shows the choices.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="title">Title that names the target.</param>
    /// <param name="text">What happened and what is asked.</param>
    /// <param name="action">Verb on the primary button.</param>
    /// <param name="choices">Choices in display order.</param>
    /// <param name="selected">Position of the choice that is selected first.</param>
    /// <param name="isLate">Whether the question follows work in the background, so that no key that is typed at this moment may answer it.</param>
    /// <returns>The selected choice, or null when the user canceled.</returns>
    internal static async Task<ChoiceItem?> AskAsync(AppShell shell, string title, string text, string action, IReadOnlyList<ChoiceItem> choices, int selected = 0, bool isLate = false)
    {
        var view = ChoiceList.Create(text, title, choices, selected);
        var options = new DialogOptions { Start = view.FocusSelected, IsLate = isLate };
        return await shell.Dialogs.ShowAsync(title, view, action, static (_, _) => Task.CompletedTask, options) ? view.Selected : null;
    }
}
