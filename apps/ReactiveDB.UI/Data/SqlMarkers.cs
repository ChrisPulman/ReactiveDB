// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Data;

/// <summary>Finds the parameters of ReactiveDB statements: $name, $1 and ?.</summary>
internal static class SqlMarkers
{
    /// <summary>Lists the parameters that a script needs.</summary>
    /// <param name="sql">Script or statement.</param>
    /// <returns>Names without the leading character, in order of appearance. Question marks are numbered from 1. PREPARE needs none, because EXECUTE gives the values.</returns>
    internal static IReadOnlyList<string> Find(string sql)
    {
        if (NativeStatement.StartsWith(sql, "PREPARE"))
        {
            return [];
        }

        var names = new List<string>();
        var position = 0;
        var words = new SqlWords(sql, '?');
        while (words.MoveNext())
        {
            string name;
            if (words.Current is "?")
            {
                position++;
                name = position.ToString(CultureInfo.InvariantCulture);
            }
            else if (words.Start > 0 && sql[words.Start - 1] is '$')
            {
                name = words.Current.ToString();
            }
            else
            {
                continue;
            }

            if (!names.Contains(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>Binds the parameters of one statement.</summary>
    /// <param name="sql">One statement.</param>
    /// <param name="values">Values by name.</param>
    /// <returns>The bound statement, or null when it has no parameters.</returns>
    /// <exception cref="ArgumentException">A value is missing.</exception>
    internal static BoundSqlParameters? Bind(string sql, IReadOnlyDictionary<string, object?> values)
    {
        var names = Find(sql);
        if (names.Count == 0)
        {
            return null;
        }

        var template = SqlParameters.Prepare(sql);
        if (!char.IsAsciiDigit(names[0][0]))
        {
            var named = new Dictionary<string, object?>(names.Count);
            foreach (var name in names)
            {
                named.Add(name, Value(values, name));
            }

            return template.BindNamed(named);
        }

        var positional = new object?[names.Count];
        for (var index = 0; index < positional.Length; index++)
        {
            positional[index] = Value(values, (index + 1).ToString(CultureInfo.InvariantCulture));
        }

        return template.Bind(positional);
    }

    /// <summary>Writes the values of parameters into a query, for readers that do not support parameters.</summary>
    /// <param name="sql">One query.</param>
    /// <param name="values">Values by name, or null for none.</param>
    /// <returns>The query without parameters.</returns>
    internal static string Inline(string sql, IReadOnlyDictionary<string, object?>? values)
    {
        if (values is null || Find(sql).Count == 0)
        {
            return sql;
        }

        var output = new StringBuilder(sql.Length);
        var copied = 0;
        var position = 0;
        var words = new SqlWords(sql, '?');
        while (words.MoveNext())
        {
            var isMark = words.Current is "?";
            if (!isMark && (words.Start == 0 || sql[words.Start - 1] is not '$'))
            {
                continue;
            }

            position += isMark ? 1 : 0;
            var name = isMark ? position.ToString(CultureInfo.InvariantCulture) : words.Current.ToString();
            _ = output.Append(sql.AsSpan(copied, words.Start - (isMark ? 0 : 1) - copied));
            NativeLiteral.AppendTyped(output, Value(values, name));
            copied = words.Start + words.Current.Length;
        }

        return output.Append(sql.AsSpan(copied)).ToString();
    }

    /// <summary>Gets a value by name.</summary>
    /// <param name="values">Values by name.</param>
    /// <param name="name">Parameter name.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">The value is missing.</exception>
    private static object? Value(IReadOnlyDictionary<string, object?> values, string name) =>
        values.TryGetValue(name, out var value) ? value : throw new ArgumentException($"Enter a value for the parameter '{name}'.", nameof(values));
}
