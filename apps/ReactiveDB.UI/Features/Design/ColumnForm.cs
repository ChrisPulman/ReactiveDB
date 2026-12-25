// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Asks for all settings of a column.</summary>
internal static class ColumnForm
{
    /// <summary>Kind of values.</summary>
    private const string TypeField = "type";

    /// <summary>Whether a value is needed.</summary>
    private const string RequiredField = "required";

    /// <summary>Whether a column belongs to the primary key.</summary>
    private const string PrimaryField = "primary";

    /// <summary>Whether a column numbers itself.</summary>
    private const string NumberedField = "numbered";

    /// <summary>Default value.</summary>
    private const string DefaultField = "default";

    /// <summary>Formula of a column.</summary>
    private const string ComputedField = "computed";

    /// <summary>Description of a column.</summary>
    private const string CommentField = "comment";

    /// <summary>Text of the title and the button for a new column.</summary>
    private const string Add = "Add column";

    /// <summary>Creates the form.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="index">Column position.</param>
    /// <returns>The form.</returns>
    internal static PartForm Create(IDataSession session, TableModel table, int index)
    {
        var dialect = session.Dialect;
        if (index < table.Columns.Count)
        {
            var column = table.Columns[index];
            return new($"Column {PartText.Column(column.Name)}", PartForms.Apply, Fields(dialect, table, column), (current, values) => Write(dialect, current, index, values));
        }

        var added = new ColumnModel(string.Empty, TypeSuggestion.For(string.Empty, dialect.Types));
        return new(Add, Add, Fields(dialect, table, added), (current, values) => Write(dialect, DesignEdits.AddColumn(current, index, dialect.Types), index, values));
    }

    /// <summary>Creates the questions.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <returns>The fields.</returns>
    private static List<FormField> Fields(ISqlDialect dialect, TableModel table, ColumnModel column)
    {
        var fields = new List<FormField>
        {
            FormField.Text(PartForms.NameField, "Name", string.IsNullOrWhiteSpace(column.Name) ? string.Empty : column.Name) with { IsRequired = true },
            FormField.EditableChoice(TypeField, "Type", SqlList.Map(dialect.Types, static type => new FormChoice(type))) with
            {
                Default = column.Type,
                IsRequired = true,
                Help = "What kind of values the column has. You can also type a size, such as VARCHAR(50).",
                IsVisible = values => DesignEdits.HasType(column with { Computed = PartForms.Optional(values.Text(ComputedField)) }, dialect),
            },
            FormField.Check(RequiredField, "Every row needs a value", column.Required),
            FormField.Check(PrimaryField, "Belongs to the primary key", DesignEdits.IsPrimary(table, column.Name)),
            FormField.Check(PartForms.UniqueField, "Each value can occur only once", DesignEdits.IsUnique(table, column.Name)),
        };
        if (Numbering(dialect, table, column) is { } numbering)
        {
            fields.Add(numbering);
        }

        fields.Add(FormField.Text(DefaultField, "Default value", column.Default ?? string.Empty) with
        {
            Help = "Used when a new row has no value. Put text in single quotes, such as 'open'.",
            IsVisible = values => !(column.IsIdentity && DesignEdits.IsNumberingFixed(column, dialect)) && !values.Flag(NumberedField) && values.Text(ComputedField).Length == 0,
        });
        if ((dialect.Features & DialectFeatures.ComputedColumns) != 0)
        {
            fields.Add(FormField.Text(ComputedField, "Formula", column.Computed ?? string.Empty) with
            {
                Hint = values => values.Text(ComputedField).Length == 0
                    ? "Leave empty for a normal column. Example: price * quantity"
                    : $"The formula writes every value, so there is no default value.{((dialect.Features & DialectFeatures.ComputedTypes) == 0 ? " It also decides the type." : string.Empty)}",
            });
        }

        if ((dialect.Features & DialectFeatures.Comments) != 0)
        {
            fields.Add(FormField.Text(CommentField, "Description", column.Comment ?? string.Empty));
        }

        return fields;
    }

    /// <summary>Creates the question about numbers for new rows.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <returns>The field, a note when the server cannot change the numbering of the stored column, or null when there is nothing to say.</returns>
    private static FormField? Numbering(ISqlDialect dialect, TableModel table, ColumnModel column)
    {
        if (DesignEdits.IsNumberingFixed(column, dialect))
        {
            return column.IsIdentity ? FormField.Note("New rows get the next number. The server cannot stop that for a stored column.") : null;
        }

        return (dialect.Features & (DialectFeatures.Identity | DialectFeatures.Sequences)) == 0 || DesignAccess.IsAttached(dialect, table.Item)
            ? null
            : FormField.Check(NumberedField, "New rows get the next number", DesignEdits.IsNumbered(column)) with
            {
                Hint = static values => values.Flag(NumberedField) ? "The next number takes the place of a default value." : string.Empty,
            };
    }

    /// <summary>Changes the column.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="index">Column position.</param>
    /// <param name="values">Answers.</param>
    /// <returns>The changed table.</returns>
    private static TableModel Write(ISqlDialect dialect, TableModel table, int index, FormValues values)
    {
        var renamed = DesignEdits.Rename(table, index, values.Text(PartForms.NameField), dialect);
        var formula = PartForms.Optional(values.Text(ComputedField));
        var before = renamed.Columns[index];
        var column = before with
        {
            Type = values.Text(TypeField),
            Required = values.Flag(RequiredField),
            Computed = formula,
            Comment = PartForms.Optional(values.Text(CommentField)),
        };
        if (!DesignEdits.HasType(column, dialect))
        {
            // The type is known again when the server has computed the new formula.
            column = column with { Type = formula == before.Computed ? before.Type : string.Empty };
        }

        var isNumbered = formula is null && (DesignEdits.IsNumberingFixed(column, dialect) ? column.IsIdentity : values.Flag(NumberedField));
        if (!isNumbered || !DesignEdits.IsNumbered(column))
        {
            column = column with { IsIdentity = isNumbered, Default = isNumbered || formula is not null ? null : PartForms.Optional(values.Text(DefaultField)) };
        }

        var unique = DesignEdits.SetUnique(DesignEdits.Set(renamed, index, column), index, values.Flag(PartForms.UniqueField));
        return DesignEdits.SetPrimary(unique, index, values.Flag(PrimaryField), dialect);
    }
}
