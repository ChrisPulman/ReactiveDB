// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Asks for an index.</summary>
internal static class IndexForm
{
    /// <summary>Columns and expressions with their order.</summary>
    private const string PartsField = "parts";

    /// <summary>Kind of index.</summary>
    private const string MethodField = "method";

    /// <summary>Condition of an index.</summary>
    private const string FilterField = "filter";

    /// <summary>Text of the title and the button for a new index.</summary>
    private const string Add = "Add index";

    /// <summary>Explanation above the questions.</summary>
    private const string Explanation = "An index makes it faster to find and sort rows by these columns. Adding and changing rows takes slightly longer.";

    /// <summary>Creates the form.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="index">Index position.</param>
    /// <param name="chosen">Columns to start with.</param>
    /// <returns>The form.</returns>
    internal static PartForm Create(IDataSession session, TableModel table, int index, string[] chosen)
    {
        // Sources without names in quotes and without expressions can only order the columns of the list.
        var isRich = (session.Dialect.Features & (DialectFeatures.QuotedNames | DialectFeatures.ExpressionIndexes)) != 0;
        if (index < table.Indexes.Count)
        {
            var entry = table.Indexes[index];
            return new($"Index {entry.Name}", PartForms.Apply, Fields(session.Dialect, table, entry, isRich, false), (current, values) => Write(current, index, values, isRich)) { Text = Explanation };
        }

        var added = new IndexModel(string.Empty, false, chosen);
        return new(Add, Add, Fields(session.Dialect, table, added, isRich, true), (current, values) => Write(current, index, values, isRich)) { Text = Explanation };
    }

    /// <summary>Creates the questions.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="entry">Index.</param>
    /// <param name="isRich">Whether the parts can have an order.</param>
    /// <param name="isNew">Whether the index does not exist yet.</param>
    /// <returns>The fields.</returns>
    private static List<FormField> Fields(ISqlDialect dialect, TableModel table, IndexModel entry, bool isRich, bool isNew)
    {
        var fields = new List<FormField>
        {
            FormField.Columns(PartForms.ColumnsField, "Columns", PartForms.Choices(table, SqlList.Map(entry.Parts, static part => IndexPart.Parse(part).Expression))) with
            {
                IsRequired = !isRich,
                Help = "The first column matters most. Move the columns to change their order.",
            },
        };
        if (isRich)
        {
            fields.Add(PartsOf(dialect, table, entry, isNew));
        }

        fields.Add(FormField.Check(PartForms.UniqueField, "Each combination of values can occur only once", entry.IsUnique));
        if ((dialect.Features & DialectFeatures.PartialIndexes) != 0)
        {
            fields.Add(FilterOf(dialect, table, entry));
        }

        if (Methods(dialect) is { Length: > 0 } methods)
        {
            fields.Add(FormField.Choice(MethodField, "Kind", methods) with { Default = entry.Method?.ToUpperInvariant() ?? string.Empty });
        }

        fields.Add(FormField.Text(PartForms.NameField, "Name", entry.Name) with { IsRequired = true, Suggest = isNew ? values => DesignNames.Index(table, Parts(values, isRich)) : null });
        return fields;
    }

    /// <summary>Asks for the parts in their order.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="entry">Index.</param>
    /// <param name="isNew">Whether the index does not exist yet.</param>
    /// <returns>The field.</returns>
    private static FormField PartsOf(ISqlDialect dialect, TableModel table, IndexModel entry, bool isNew)
    {
        var accepts = (dialect.Features & DialectFeatures.ExpressionIndexes) != 0;
        var field = FormField.Text(PartsField, accepts ? "Columns and expressions" : "Columns and order", isNew ? string.Empty : SqlParts.Join(IndexOrder.Read(entry))) with
        {
            IsRequired = true,
            Suggest = isNew ? static values => SqlParts.Join(values.Columns(PartForms.ColumnsField)) : null,
            Help = accepts ? "Example: lower(name), created_at DESC" : "Example: name, created_at DESC",
        };
        return dialect != SqlDialects.Native ? field : field with
        {
            Help = "Example: lower(name), city. A text column can be used as lower, upper, trim, ltrim or rtrim, so that searches for lower(name) = 'ann' are fast.",
            Validate = values => NativeIndex.PartsProblem(table, SqlParts.Split(values.Text(PartsField))),
        };
    }

    /// <summary>Asks which rows the index holds.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="entry">Index.</param>
    /// <returns>The field.</returns>
    private static FormField FilterOf(ISqlDialect dialect, TableModel table, IndexModel entry)
    {
        var field = FormField.Text(FilterField, "Only rows where (optional)", entry.Filter ?? string.Empty);
        return dialect != SqlDialects.Native ? field with { Placeholder = "status = 'open'" } : field with
        {
            Placeholder = "closed IS NULL",
            Help = "One column that IS NULL, that IS NOT NULL, or that equals a whole number, such as state = 1. Other rows are left out.",
            Validate = values => NativeIndex.FilterProblem(table, values.Text(FilterField)),
        };
    }

    /// <summary>Changes the index.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Index position.</param>
    /// <param name="values">Answers.</param>
    /// <param name="isRich">Whether the parts can have an order.</param>
    /// <returns>The changed table.</returns>
    private static TableModel Write(TableModel table, int index, FormValues values, bool isRich)
    {
        var stored = index < table.Indexes.Count ? table.Indexes[index] : null;
        var changed = new IndexModel(
            values.Text(PartForms.NameField),
            values.Flag(PartForms.UniqueField),
            IndexOrder.Change(stored, Parts(values, isRich)),
            PartForms.Optional(values.Text(MethodField)),
            PartForms.Optional(values.Text(FilterField)),
            stored?.Definition);
        return table with { Indexes = DesignEdits.With(table.Indexes, index, changed) };
    }

    /// <summary>Gets the chosen columns and expressions.</summary>
    /// <param name="values">Answers.</param>
    /// <param name="isRich">Whether the parts can have an order.</param>
    /// <returns>The parts.</returns>
    private static IReadOnlyList<string> Parts(FormValues values, bool isRich) => isRich ? SqlParts.Split(values.Text(PartsField)) : values.Columns(PartForms.ColumnsField);

    /// <summary>Lists the kinds of indexes that a source has.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <returns>The kinds, usual one first, or an empty list when there is only one.</returns>
    private static FormChoice[] Methods(ISqlDialect dialect) => dialect switch
    {
        _ when dialect == SqlDialects.PostgreSql =>
        [
            new("Sorted: for most columns", string.Empty),
            new("Words, lists and JSON (gin)", "GIN"),
            new("Shapes, ranges and nearby values (gist)", "GIST"),
            new("Very large tables that grow in order (brin)", "BRIN"),
            new("Equal values only (hash)", "HASH"),
        ],
        _ when dialect == SqlDialects.MySql =>
        [
            new("Sorted: for most columns", string.Empty),
            new("Words in long texts (full text)", "FULLTEXT"),
            new("Places and shapes (spatial)", "SPATIAL"),
        ],
        _ => [],
    };
}
