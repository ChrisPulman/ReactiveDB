// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Recognizes calls and constants that an access method can answer.</summary>
internal static class SqlMethodCall
{
    /// <summary>Regex group of a table qualifier.</summary>
    private const string QualifierGroup = "qualifier";

    /// <summary>A function name before its argument list.</summary>
    private static readonly Regex Header = new(
        @"\A(?<name>\w+)\s*\(",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>A column with an optional source alias.</summary>
    private static readonly Regex Column = new(
        @"\A\s*(?:(?<qualifier>\w+)\s*\.\s*)?(?<name>\w+)\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Reads an expression that is exactly one call with two arguments.</summary>
    /// <param name="text">Trimmed expression.</param>
    /// <returns>Uppercase name and arguments, or null.</returns>
    internal static (string Name, string[] Arguments)? Read(string text)
    {
        var header = Header.Match(text);
        if (!header.Success || SqlNesting.Close(text, header.Length) != text.Length - 1)
        {
            return null;
        }

        var arguments = SqlGrammar.Split(text[header.Length..^1]);
        return arguments is [_, _] ? (header.Groups["name"].Value.ToUpperInvariant(), arguments) : null;
    }

    /// <summary>Resolves an argument to a table column.</summary>
    /// <param name="layout">Table declaration.</param>
    /// <param name="source">Table name or alias of the statement.</param>
    /// <param name="text">Argument.</param>
    /// <returns>Column position, or a negative number for a struct field, an outer column or another expression.</returns>
    internal static int Position(SqlLayout layout, string source, string text)
    {
        var groups = Column.Match(text).Groups;
        var qualifier = groups[QualifierGroup];
        return qualifier.Success && !qualifier.Value.Equals(source, StringComparison.OrdinalIgnoreCase)
            ? -1
            : layout.Selectors.IndexOf(groups["name"].Value);
    }

    /// <summary>Evaluates an argument that needs neither a row nor statement state.</summary>
    /// <param name="text">Argument.</param>
    /// <param name="bindings">Loaded extension functions.</param>
    /// <returns>The value, or null when the argument is null or not constant.</returns>
    internal static object? Constant(string text, SqlStatementBindings? bindings)
    {
        if (SqlRandom.ContainsCall(text) || bindings?.ContainsVolatileApplication(text) == true)
        {
            return null;
        }

        var scope = new Dictionary<string, Func<object?, object?>>(StringComparer.OrdinalIgnoreCase);
        bindings?.Map(scope);
        try
        {
            return new SqlExpression<object?>(text, scope, true).Bind()(null);
        }
        catch (Exception)
        {
            // The complete query reports the error or reads the argument for each row.
            return null;
        }
    }
}
