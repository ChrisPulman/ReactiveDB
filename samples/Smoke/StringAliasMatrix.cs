// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB;

namespace Smoke;

/// <summary>Shared SQL probes for the package consumer and TUnit.</summary>
internal static class StringAliasMatrix
{
    /// <summary>Function families and argument templates with a text input slot.</summary>
    private static readonly (string Canonical, string Aliases, string Arguments)[] Families =
    [
        ("length", "len char_length character_length", "@"),
        ("unicode", "ord", "@"),
        ("lower", "lcase", "@"),
        ("upper", "ucase", "@"),
        ("substring", "substr", "@,1,2"),
        ("substring_grapheme", "substr_grapheme", "@,1,2"),
        ("array_slice", "list_slice", "@,1,2"),
        ("starts_with", "prefix", "@,'😀'"),
        ("ends_with", "suffix", "@,'i'"),
        ("instr", "strpos position", "@,'i'"),
        ("string_split", "split str_split string_to_array", "@,'i'"),
        ("string_split_regex", "str_split_regex regexp_split_to_array", "@,'[i]'"),
        ("to_base64", "base64", "encode(@)"),
        ("hex", "to_hex", "@"),
        ("bin", "to_binary", "@"),
        ("unhex", "from_hex", "hex(@)"),
        ("unbin", "from_binary", "bin(@)"),
        ("format_bytes", "formatReadableSize pg_size_pretty", "strlen(@)"),
        ("levenshtein", "editdist3", "@,''"),
        ("hamming", "mismatches", "@,@"),
    ];

    /// <summary>Compares each spelling under a culture scoped to this asynchronous flow.</summary>
    /// <param name="culture">Culture name.</param>
    /// <returns>Completion of all comparisons.</returns>
    /// <exception cref="InvalidOperationException">An alias diverged from its canonical function.</exception>
    internal static async Task VerifyAsync(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var snapshot = new Database().Current;
            foreach (var (canonical, aliases, template) in Families)
            {
                foreach (var alias in aliases.Split(' '))
                {
                    foreach (var input in new[] { "''", "NULL::VARCHAR", "'😀Ii'" })
                    {
                        var args = template.Replace("@", input, StringComparison.Ordinal);
                        var left = $"{canonical}({args})";
                        var right = $"{alias}({args})";
                        var sql = $"SELECT {left} AS a, {right} AS b, typeof({left}) AS ta, typeof({right}) AS tb";
                        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
                        if (!Equivalent(row))
                        {
                            throw new InvalidOperationException($"{culture} {sql} returned {row["a"]} ({row["ta"]}) and {row["b"]} ({row["tb"]}).");
                        }
                    }

                    await RejectAsync(snapshot, canonical).ConfigureAwait(false);
                    await RejectAsync(snapshot, alias).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Compares binary and list contents and both runtime and declared types.</summary>
    /// <param name="row">Paired result.</param>
    /// <returns>Whether all fields agree.</returns>
    private static bool Equivalent(IReadOnlyDictionary<string, object?> row)
    {
        var equal = (row["a"], row["b"]) switch
        {
            (byte[] first, byte[] second) => first.AsSpan().SequenceEqual(second),
            (IReadOnlyList<object?> first, IReadOnlyList<object?> second) => first.SequenceEqual(second),
            _ => Equals(row["a"], row["b"]),
        };
        return equal && row["a"]?.GetType() == row["b"]?.GetType() && row["ta"] is string && Equals(row["ta"], row["tb"]);
    }

    /// <summary>Checks the exact SQL error category for malformed arity.</summary>
    /// <param name="snapshot">Empty catalog.</param>
    /// <param name="name">Function spelling.</param>
    /// <returns>Completion of the negative probe.</returns>
    /// <exception cref="InvalidOperationException">A malformed call returned a row.</exception>
    private static async Task RejectAsync(DatabaseSnapshot snapshot, string name)
    {
        try
        {
            _ = await snapshot.QuerySql($"SELECT {name}()", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        }
        catch (FormatException)
        {
            return;
        }

        throw new InvalidOperationException($"{name} accepted zero arguments.");
    }
}
