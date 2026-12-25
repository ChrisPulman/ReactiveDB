// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Dialogs that every place with a table design uses.</summary>
internal static class DesignDialogs
{
    /// <summary>Asks for the details of a part and changes the design.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="design">Design.</param>
    /// <param name="line">Place of the part. An index after the last item adds one.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task EditAsync(AppShell shell, IDataSession session, TableDesign design, DesignLine line)
    {
        var form = PartForms.Create(session, design.Current, line);
        if (await FormDialog.ShowAsync(shell, form.ToSpec()) is { } values)
        {
            design.Edit(null, table => form.Apply(table, values));
        }
    }
}
