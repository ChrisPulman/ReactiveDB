// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Chooses the form for a part of a table, and creates the questions that several forms share.</summary>
internal static class PartForms
{
    /// <summary>Name of a part.</summary>
    internal const string NameField = "name";

    /// <summary>Columns of a part.</summary>
    internal const string ColumnsField = "columns";

    /// <summary>Statement, condition or body.</summary>
    internal const string TextField = "text";

    /// <summary>Whether values may occur only once.</summary>
    internal const string UniqueField = "unique";

    /// <summary>Text of buttons that accept a changed part.</summary>
    internal const string Apply = "Apply";

    /// <summary>Creates the form for a part.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table before the change.</param>
    /// <param name="line">Place of the part. An index after the last item adds one.</param>
    /// <param name="chosen">Columns to start with for a new part.</param>
    /// <returns>The form.</returns>
    internal static PartForm Create(IDataSession session, TableModel table, DesignLine line, params string[] chosen) => line.Part switch
    {
        DesignPart.Keys => KeyForm.Create(session, table, line.Index, chosen),
        DesignPart.References => ReferenceForm.Create(session, table, line.Index, chosen),
        DesignPart.Checks => CheckForm.Create(session, table, line.Index),
        DesignPart.Indexes => IndexForm.Create(session, table, line.Index, chosen),
        DesignPart.Triggers => TriggerForm.Create(session, table, line.Index),
        _ => ColumnForm.Create(session, table, line.Index),
    };

    /// <summary>Asks for a name where the source keeps one.</summary>
    /// <param name="fields">Receives the field.</param>
    /// <param name="session">Source.</param>
    /// <param name="name">Current name, or null.</param>
    internal static void AddName(List<FormField> fields, IDataSession session, string? name)
    {
        if (HasNames(session))
        {
            fields.Add(FormField.Text(NameField, "Name (optional)", name ?? string.Empty) with { Help = "The source chooses a name when this is empty." });
        }
    }

    /// <summary>Reports whether keys, references and checks can have names.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether they can.</returns>
    internal static bool HasNames(IDataSession session) => (session.Dialect.Features & DialectFeatures.NamedChecks) != 0;

    /// <summary>Lists the columns of a table with the used ones first.</summary>
    /// <param name="table">Table.</param>
    /// <param name="used">Used columns in their order.</param>
    /// <returns>The choices.</returns>
    internal static FormChoice[] Choices(TableModel table, IReadOnlyList<string> used)
    {
        var choices = new List<FormChoice>(table.Columns.Count);
        foreach (var name in used)
        {
            if (table.Column(name) is { } column)
            {
                choices.Add(new(PartText.Column(column.Name), column.Name, column.Type, true));
            }
        }

        foreach (var column in table.Columns)
        {
            if (!string.IsNullOrWhiteSpace(column.Name) && !SqlList.Contains(used, column.Name))
            {
                choices.Add(new(column.Name, null, column.Type));
            }
        }

        return [.. choices];
    }

    /// <summary>Converts an empty text to a missing one.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The text, or null.</returns>
    internal static string? Optional(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
