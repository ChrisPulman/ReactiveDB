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
    /// <returns>Place of the part after the dialog, or null when the table has it no more.</returns>
    internal static async Task<DesignLine?> EditAsync(AppShell shell, IDataSession session, TableDesign design, DesignLine line)
    {
        var before = design.Current;
        var form = PartForms.Create(session, before, line);
        var values = await FormDialog.ShowAsync(shell, form.ToSpec());

        // The table can have been read again behind the form, and then the part can be at another place.
        var place = PartEdits.Follow(before, line, design.Current);
        if (values is null)
        {
            return place;
        }

        if (place is null)
        {
            shell.Work.Fail($"{design.Current.Item.Name} does not have this part any more, so its settings were not changed.");
            return null;
        }

        var current = ReferenceEquals(before, design.Current) ? form : PartForms.Create(session, design.Current, place);
        design.Edit(null, table => current.Apply(table, values));
        return place;
    }
}
