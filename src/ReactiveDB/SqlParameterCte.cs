// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validates read-only definitions in parameterized WITH queries and insertions.</summary>
internal static class SqlParameterCte
{
    /// <summary>Checks each CTE body and its terminal query without executing SQL.</summary>
    /// <param name="sql">Canonical, single-statement template.</param>
    /// <exception cref="FormatException">A definition is malformed or contains a nonquery statement.</exception>
    internal static void Validate(string sql)
    {
        var pending = new Stack<string>();
        var terminal = Definitions(sql.TrimStart()["WITH".Length..], pending);
        if (Verb(terminal) != "INSERT")
        {
            pending.Push(terminal);
        }

        while (pending.TryPop(out var query))
        {
            var text = query.TrimStart();
            var verb = Verb(text);
            if (verb == "WITH")
            {
                pending.Push(Definitions(text[verb.Length..], pending));
            }
            else if (verb is not ("SELECT" or "VALUES"))
            {
                throw new FormatException("Parameterized WITH statements require SELECT or VALUES query bodies and a query or outer INSERT result.");
            }
        }
    }

    /// <summary>Reads a statement's leading keyword with an identifier boundary.</summary>
    /// <param name="text">Statement text.</param>
    /// <returns>Uppercase leading keyword.</returns>
    internal static string Verb(string text)
    {
        var span = text.AsSpan().TrimStart();
        var length = 0;
        while (length < span.Length && (char.IsAsciiLetterOrDigit(span[length]) || span[length] == '_'))
        {
            length++;
        }

        return span[..length].ToString().ToUpperInvariant();
    }

    /// <summary>Collects definitions and returns the terminal query.</summary>
    /// <param name="text">Text following WITH.</param>
    /// <param name="pending">Definitions awaiting read-only validation.</param>
    /// <returns>Terminal statement.</returns>
    /// <exception cref="FormatException">A definition is malformed or repeated.</exception>
    private static string Definitions(string text, Stack<string> pending)
    {
        var modifier = SqlNesting.Recursive.Match(text);
        text = text[modifier.Length..];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            var header = SqlNesting.Header.Match(text);
            if (!header.Success || !names.Add(header.Groups["name"].Value))
            {
                throw new FormatException("Expected a unique WITH name and an AS subquery.");
            }

            var close = SqlNesting.Close(text, header.Length);
            pending.Push(text[header.Length..close]);
            text = text[(close + 1)..].TrimStart();
            if (!text.StartsWith(','))
            {
                return text;
            }

            text = text[1..];
        }
    }
}
