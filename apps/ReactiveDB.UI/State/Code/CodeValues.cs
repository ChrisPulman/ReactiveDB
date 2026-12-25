// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Code;

/// <summary>Writes the values of parameters into a statement, for requests that a source answers only without parameters.</summary>
internal static class CodeValues
{
    /// <summary>Replaces the parameters by their values.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Statement as it is sent.</param>
    /// <param name="values">Values by the name of the parameter, or null.</param>
    /// <returns>The statement without these parameters.</returns>
    internal static string Write(IDataSession session, string sql, IReadOnlyDictionary<string, object?>? values)
    {
        if (values is null || values.Count == 0)
        {
            return sql;
        }

        var scanner = new CodeScanner(CodeSyntax.For(session), sql);
        var (text, copied) = (new StringBuilder(sql.Length), 0);
        while (scanner.MoveNext())
        {
            var token = scanner.Current;
            if (token.Kind is not CodeTokenKind.Parameter || !values.TryGetValue(token.In(sql)[1..].ToString(), out var value))
            {
                continue;
            }

            // Two minus signs in a row would start a comment.
            var literal = session.Dialect.Literal(value);
            _ = text.Append(sql.AsSpan(copied, token.Start - copied)).Append(literal.StartsWith('-') ? $"({literal})" : literal);
            copied = token.End;
        }

        return text.Append(sql.AsSpan(copied)).ToString();
    }
}
