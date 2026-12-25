// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Form with one text for tests of the keyboard.</summary>
internal static class FakeForm
{
    /// <summary>Identifier of the field.</summary>
    private const string Field = "name";

    /// <summary>Asks for a text.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The text, which is empty when the user cancels the form.</returns>
    internal static async Task<string> ShowAsync(AppShell shell) =>
        await FormDialog.ShowAsync(shell, new("Name", "Create", [FormField.Text(Field, "Name")])) is { } values ? values.Text(Field) : string.Empty;
}
