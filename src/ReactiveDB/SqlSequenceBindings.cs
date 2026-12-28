// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Statement-local sequence accessors, shared by nested query scopes.</summary>
internal sealed class SqlSequenceBindings
{
    /// <summary>Sequence allocation function.</summary>
    private const string Advance = "NEXTVAL";

    /// <summary>Consumes complete quoted strings before looking for counter functions.</summary>
    private static readonly Regex Calls = new(
        @"'(?:[^']|'')*'|\b(?:NEXTVAL|CURRVAL)\s*\(\s*'\w+'\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Functions indexed by canonical call spelling.</summary>
    private readonly Dictionary<string, Func<long>> _calls = [];

    /// <summary>Connection random stream when a catalog binds this statement.</summary>
    private SqlConnectionRandom? _random;

    /// <summary>Binds all literal counter names before reading the first input row.</summary>
    /// <param name="sql">SQL input.</param>
    /// <param name="sequences">Visible catalog version.</param>
    /// <param name="writer">Active transaction, if any.</param>
    /// <param name="random">Connection random owner.</param>
    /// <returns>Bindings when this query uses counter functions.</returns>
    internal static SqlSequenceBindings? Bind(string sql, ImmutableDictionary<string, SqlSequence> sequences, DatabaseTransaction? writer, SqlConnectionRandom? random = null)
    {
        if (!UsesConnection(sql))
        {
            random = null;
        }

        if (random is null && !sql.Contains(Advance, StringComparison.OrdinalIgnoreCase) && !sql.Contains("currval", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        SqlSequenceBindings? result = random is null ? null : new() { _random = random };
        foreach (var match in Calls.EnumerateMatches(sql))
        {
            var call = sql.AsSpan(match.Index, match.Length);
            if (call[0] == '\'')
            {
                continue;
            }

            result ??= new();
            var function = call[..Advance.Length];
            var name = call[(call.IndexOf('\'') + 1)..call.LastIndexOf('\'')].ToString();
            var key = $"{function}('{name}')";
            result._calls[key] = Accessor(name, function, sequences[name], writer);
        }

        return result;
    }

    /// <summary>Recognizes both supported sequence functions.</summary>
    /// <param name="name">Function identifier.</param>
    /// <returns>Whether the identifier names a counter operation.</returns>
    internal static bool IsFunction(string name) => name.Equals(Advance, StringComparison.OrdinalIgnoreCase) || name.Equals("CURRVAL", StringComparison.OrdinalIgnoreCase);

    /// <summary>Detects ordering keys that use a sequence projection.</summary>
    /// <param name="expressions">Original expressions.</param>
    /// <param name="names">Bound output names.</param>
    /// <param name="order">Resolved ordering.</param>
    /// <returns>Whether to retain the projection evaluated during sorting.</returns>
    internal static bool Ordered(string[] expressions, string[] names, SqlOrder[] order)
    {
        foreach (var key in order)
        {
            for (var index = 0; index < names.Length; index++)
            {
                if (names[index].Equals(key.Name, StringComparison.OrdinalIgnoreCase) && ContainsCall(expressions[index]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Checks for functions that require connection state.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Whether to attach the connection.</returns>
    internal static bool UsesConnection(string sql) =>
        sql.Contains("current_setting", StringComparison.OrdinalIgnoreCase)
        || sql.Contains("getvariable", StringComparison.OrdinalIgnoreCase) || sql.Contains("random", StringComparison.OrdinalIgnoreCase) || sql.Contains("setseed", StringComparison.OrdinalIgnoreCase);

    /// <summary>Registers accessors after wildcard expansion.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="columns">Scalar expression bindings.</param>
    internal void Map<T>(Dictionary<string, Func<T, object?>> columns)
    {
        if (_random is not null)
        {
            columns[SqlConnectionRandom.Key] = _random.Read;
        }

        foreach (var (key, read) in _calls)
        {
            columns[key] = SqlStaticType.Attach<T>(_ => read(), "BIGINT");
        }
    }

    /// <summary>Distinguishes an actual call from a label or a string literal.</summary>
    /// <param name="expression">Unbound select item.</param>
    /// <returns>Whether evaluating the item accesses a counter.</returns>
    private static bool ContainsCall(string expression)
    {
        foreach (var match in Calls.EnumerateMatches(expression))
        {
            if (expression[match.Index] != '\'')
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Chooses between pinned reads and live transaction state.</summary>
    /// <param name="name">Sequence identifier.</param>
    /// <param name="function">Counter operation.</param>
    /// <param name="sequence">Pinned sequence state.</param>
    /// <param name="writer">Transaction for mutable queries.</param>
    /// <returns>Per-evaluation counter function.</returns>
    /// <exception cref="InvalidOperationException">An advancement requires a transaction.</exception>
    private static Func<long> Accessor(string name, ReadOnlySpan<char> function, SqlSequence sequence, DatabaseTransaction? writer)
    {
        if (function.Equals(Advance, StringComparison.OrdinalIgnoreCase))
        {
            return writer is null ? throw new InvalidOperationException("NEXTVAL requires a write transaction.") : () => writer.NextValue(name);
        }

        return writer is null
            ? () => sequence.Current ?? throw new InvalidOperationException($"Sequence '{name}' has no current value.")
            : () => writer.CurrentValue(name);
    }
}
