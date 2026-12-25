// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Writes pending changes as a script that a person can read before saving. The editor itself binds the values.</summary>
internal static class ChangeScript
{
    /// <summary>Largest number of statements written.</summary>
    private const int MaximumStatements = 1000;

    /// <summary>Largest number of characters written for one value.</summary>
    private const int MaximumLiteral = 1000;

    /// <summary>Largest number of bytes written for one value.</summary>
    private const int MaximumBytes = 200;

    /// <summary>Writes the statements.</summary>
    /// <param name="plan">Changes.</param>
    /// <param name="dialect">Writes names and literals.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <returns>A readable script.</returns>
    internal static string Write(ChangePlan plan, ISqlDialect dialect, ProviderDialect? provider)
    {
        var isSqlServer = ReferenceEquals(provider, ProviderDialect.SqlServer);
        var script = new StringBuilder(isSqlServer ? "BEGIN TRANSACTION;" : "BEGIN;").AppendLine();
        var name = dialect.Relation(plan.Table.Item);
        var written = 0;
        foreach (var change in plan.Deletes)
        {
            AppendStatement($"DELETE FROM {name}{Where(plan, change, dialect)};");
        }

        foreach (var change in plan.Updates.FindAll(static change => change.Values.Length != 0))
        {
            var values = Join(change.Values, value => $"{AssignedName.Write(Name(plan, value.Column), dialect, provider)} = {Literal(plan, value, dialect, provider)}");
            AppendStatement($"UPDATE {name} SET {values}{Where(plan, change, dialect)};");
        }

        var empty = ReferenceEquals(provider, ProviderDialect.MySql) ? "() VALUES ()" : "DEFAULT VALUES";
        foreach (var change in plan.Inserts)
        {
            var set = Array.FindAll(change.Values, static value => value.Value is not DefaultValue);
            var columns = Join(set, value => AssignedName.Write(Name(plan, value.Column), dialect, provider));
            var values = Join(set, value => Literal(plan, value, dialect, provider));
            AppendStatement($"INSERT INTO {name} {(columns.Length == 0 ? empty : $"({columns}) VALUES ({values})")};");
        }

        return script.Append(Hidden(written - MaximumStatements)).Append(isSqlServer ? "COMMIT TRANSACTION;" : "COMMIT;").ToString();

        void AppendStatement(string statement)
        {
            written++;
            _ = written > MaximumStatements ? script : script.AppendLine(statement);
        }
    }

    /// <summary>Gets a column name.</summary>
    /// <param name="plan">Changes.</param>
    /// <param name="column">Position.</param>
    /// <returns>The name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Name(ChangePlan plan, int column) => plan.Table.Columns[column].Name;

    /// <summary>Counts the statements that were left out.</summary>
    /// <param name="count">Number of statements, which is negative when all were written.</param>
    /// <returns>A comment line, or an empty string.</returns>
    private static string Hidden(int count) => count switch
    {
        <= 0 => string.Empty,
        1 => $"-- 1 more statement{Environment.NewLine}",
        _ => $"-- {count:N0} more statements{Environment.NewLine}",
    };

    /// <summary>Joins text for every changed column.</summary>
    /// <param name="values">Positions and values.</param>
    /// <param name="format">Formats one column.</param>
    /// <returns>Text separated by commas.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Join((int Column, object? Value)[] values, Converter<(int Column, object? Value), string> format) => string.Join(", ", Array.ConvertAll(values, format));

    /// <summary>Writes the condition that finds a row.</summary>
    /// <param name="plan">Changes.</param>
    /// <param name="change">Change of a stored row.</param>
    /// <param name="dialect">Writes names and literals.</param>
    /// <returns>The condition.</returns>
    private static string Where(ChangePlan plan, PlannedChange change, ISqlDialect dialect)
    {
        var conditions = new string[plan.Key.Length];
        for (var index = 0; index < conditions.Length; index++)
        {
            conditions[index] = $"{dialect.Column(Name(plan, plan.Key[index]))} = {dialect.Literal(change.Key.Values[index], plan.Table.Columns[plan.Key[index]].Type)}";
        }

        return $" WHERE {string.Join(" AND ", conditions)}";
    }

    /// <summary>Writes a value, shortening it when it would fill the page.</summary>
    /// <param name="plan">Changes.</param>
    /// <param name="value">Column position and value.</param>
    /// <param name="dialect">Writes literals.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <returns>SQL.</returns>
    private static string Literal(ChangePlan plan, (int Column, object? Value) value, ISqlDialect dialect, ProviderDialect? provider)
    {
        var column = plan.Table.Columns[value.Column];
        return value.Value switch
        {
            DefaultValue => ServerStatements.Default(column, provider),
            byte[] { Length: > MaximumBytes } bytes => $"/* {bytes.Length:N0} bytes */",
            string { Length: > MaximumLiteral } text => $"/* {text.Length:N0} characters */",
            IEnumerable nested and not (string or byte[]) => dialect.Literal(ValueText.For(nested, ColumnFormats.For(provider, column.Type)), column.Type),
            _ => dialect.Literal(value.Value, column.Type),
        };
    }
}
