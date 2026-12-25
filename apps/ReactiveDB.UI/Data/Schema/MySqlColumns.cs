// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes complete column definitions, which MySQL needs for every change of a column. Attributes that the model does not hold come from the stored statement.</summary>
/// <param name="definition">Stored CREATE TABLE statement, or null.</param>
/// <param name="renamed">Renamed columns.</param>
internal sealed class MySqlColumns(string? definition, SqlRename? renamed)
{
    /// <summary>Attributes of the stored columns.</summary>
    private readonly SqlDefinition _stored = new(definition);

    /// <summary>Writes a column with its name.</summary>
    /// <param name="column">Column.</param>
    /// <param name="isNumbered">Whether it numbers new rows at this point.</param>
    /// <param name="isRetyped">Whether the type changes, which makes a check for documents useless.</param>
    /// <returns>The clause.</returns>
    internal string Write(ColumnModel column, bool isNumbered, bool isRetyped = false)
    {
        var original = column.Original ?? column.Name;
        var type = Require.Text(column.Type, $"Choose a type for {column.Name}.");
        var text = new StringBuilder($"{MySqlTables.Names.Name(column.Name)} {type}");
        if (MySqlTypes.Shape(type).Family is TypeFamily.Text)
        {
            Append(text, " CHARACTER SET ", _stored.After(original, "CHARACTER SET"));
            Append(text, " COLLATE ", _stored.After(original, "COLLATE"));
        }

        if (string.IsNullOrWhiteSpace(column.Computed))
        {
            _ = text.Append(column.Required ? " NOT NULL" : " NULL").Append(Value(column, isNumbered));
            Append(text, " ON UPDATE ", _stored.After(original, "ON UPDATE"));
        }
        else
        {
            _ = text.Append(Computed(column.Computed, original));
        }

        Append(text, " COMMENT ", column.Comment is null ? _stored.After(original, "COMMENT") : MySqlLiteral.Comment(column.Comment));
        Append(text, " CHECK ", Check(original, isRetyped));
        return text.ToString();
    }

    /// <summary>Appends an attribute that the stored column has.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="attribute">Attribute.</param>
    /// <param name="value">Value, or null.</param>
    private static void Append(StringBuilder text, string attribute, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            _ = text.Append(attribute).Append(value);
        }
    }

    /// <summary>Writes how a column gets its value when none is given.</summary>
    /// <param name="column">Column.</param>
    /// <param name="isNumbered">Whether it numbers new rows.</param>
    /// <returns>The clause, or an empty string.</returns>
    private static string Value(ColumnModel column, bool isNumbered)
    {
        if (column.IsIdentity)
        {
            return isNumbered ? " AUTO_INCREMENT" : string.Empty;
        }

        return string.IsNullOrWhiteSpace(column.Default) ? string.Empty : $" DEFAULT {SqlDefault.Write(column.Default)}";
    }

    /// <summary>Writes how a computed column gets its value. MariaDB accepts no requirement on such a column.</summary>
    /// <param name="expression">Expression.</param>
    /// <param name="original">Stored column name.</param>
    /// <returns>The clause.</returns>
    private string Computed(string expression, string original)
    {
        var isStored = _stored.Has(original, "STORED") || _stored.Has(original, "PERSISTENT");
        return $" GENERATED ALWAYS AS ({expression.Trim()}) {(isStored ? "STORED" : "VIRTUAL")}";
    }

    /// <summary>Reads the condition of a stored column. MariaDB adds one to columns for documents, which another type does not need.</summary>
    /// <param name="original">Stored column name.</param>
    /// <param name="isRetyped">Whether the type changes.</param>
    /// <returns>The condition with the new names, or null.</returns>
    private string? Check(string original, bool isRetyped)
    {
        var check = _stored.After(original, "CHECK");
        var isUseless = isRetyped && check?.Contains("json_valid", StringComparison.OrdinalIgnoreCase) == true;
        return isUseless ? null : renamed?.Optional(check) ?? check;
    }
}
