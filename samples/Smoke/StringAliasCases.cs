// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using ReactiveDB;

namespace Smoke;

/// <summary>Compares every supported text and binary alias with its canonical function (STRINGS-17).</summary>
internal static class StringAliasCases
{
    /// <summary>Expected result of rejected arguments.</summary>
    private const string Rejected = nameof(FormatException);

    /// <summary>Expected result of a null VARCHAR.</summary>
    private const string NullText = "null VARCHAR";

    /// <summary>Expected result of an empty VARCHAR.</summary>
    private const string EmptyText = "String: VARCHAR";

    /// <summary>Call without arguments.</summary>
    private const string None = "";

    /// <summary>Canonical functions, their aliases, and arguments with the exact value and SQL type.</summary>
    private static readonly (string Canonical, string Aliases, (string Arguments, string Expected)[] Calls)[] Groups =
    [
        ("length", "len char_length character_length",
        [
            ("''", "Int64:0 BIGINT"),
            ("NULL", "null BIGINT"),
            ("'a😀é'", "Int64:3 BIGINT"),
            ("BLOB '\\xF0'", Rejected),
            (None, Rejected),
            ("'a', 'b'", Rejected),
        ]),
        ("unicode", "ord",
        [
            ("''", "Int32:-1 INTEGER"),
            ("NULL", "null INTEGER"),
            ("'😀'", "Int32:128512 INTEGER"),
            (None, Rejected),
            ("'a', 'b'", Rejected),
        ]),
        ("substring", "substr",
        [
            ("'', 1", EmptyText),
            ("NULL, 1", NullText),
            ("'a😀é', 2, 1", "String:😀 VARCHAR"),
            ("'a😀é', -1", "String:é VARCHAR"),
            ("'abc', 1, NULL", NullText),
            ("'abc', 'x'", Rejected),
            ("'abc'", Rejected),
            ("'abc', 1, 2, 3", Rejected),
        ]),
        ("substring_grapheme", "substr_grapheme",
        [
            ("'', 1", EmptyText),
            ("NULL, 1", NullText),
            ("'a👩‍💻b', 2, 1", "String:👩‍💻 VARCHAR"),
            ("'abc', 'x'", Rejected),
            ("'abc'", Rejected),
        ]),
        ("lower", "lcase",
        [
            ("''", EmptyText),
            ("NULL", NullText),
            ("'AÉ😀Iİ'", "String:aé😀iİ VARCHAR"),
            (None, Rejected),
            ("'a', 'b'", Rejected),
        ]),
        ("upper", "ucase",
        [
            ("''", EmptyText),
            ("NULL", NullText),
            ("'aé😀iı'", "String:AÉ😀Iı VARCHAR"),
            (None, Rejected),
            ("'a', 'b'", Rejected),
        ]),
        ("starts_with", "prefix",
        [
            ("'', ''", "Boolean:True BOOLEAN"),
            ("NULL, 'a'", "null BOOLEAN"),
            ("'a', NULL", "null BOOLEAN"),
            ("'😀b', '😀'", "Boolean:True BOOLEAN"),
            ("'I', 'i'", "Boolean:False BOOLEAN"),
            ("'a'", Rejected),
        ]),
        ("ends_with", "suffix",
        [
            ("'', ''", "Boolean:True BOOLEAN"),
            ("NULL, 'a'", "null BOOLEAN"),
            ("'a', NULL", "null BOOLEAN"),
            ("'b😀', '😀'", "Boolean:True BOOLEAN"),
            ("'I', 'ı'", "Boolean:False BOOLEAN"),
            ("'a'", Rejected),
        ]),
        ("instr", "strpos",
        [
            ("'', ''", "Int32:1 INTEGER"),
            ("NULL, 'a'", "null INTEGER"),
            ("'a', NULL", "null INTEGER"),
            ("'a😀b😀', '😀'", "Int32:2 INTEGER"),
            ("'a'", Rejected),
            ("'a', 'b', 'c'", Rejected),
        ]),
        ("instr", "position",
        [
            ("'', ''", "Int32:1 INTEGER"),
            ("NULL, 'a'", "null INTEGER"),
            ("'a', NULL", "null INTEGER"),
            ("'a😀b😀', '😀'", "Int32:2 INTEGER"),
        ]),
        ("string_split", "split str_split string_to_array",
        [
            ("'', ','", "List:[] VARCHAR[]"),
            ("NULL, ','", "null VARCHAR[]"),
            ("'a😀b😀', '😀'", "List:[a,b,] VARCHAR[]"),
            ("'😀é', ''", "List:[😀,é] VARCHAR[]"),
            ("'a'", Rejected),
            ("'a', 'b', 'c'", Rejected),
        ]),
        ("string_split_regex", "str_split_regex regexp_split_to_array",
        [
            ("'', ','", "List:[] VARCHAR[]"),
            ("NULL, ','", "null VARCHAR[]"),
            ("'a😀b', '[😀]'", "List:[a,b] VARCHAR[]"),
            ("'aIb', 'i', 'i'", "List:[a,b] VARCHAR[]"),
            ("'a', '['", Rejected),
            ("'a', 'a', 'z'", Rejected),
            ("'a'", Rejected),
        ]),
        ("array_extract", "list_extract list_element",
        [
            ("'', 1", NullText),
            ("NULL::VARCHAR, 1", NullText),
            ("'a😀é', 2", "String:😀 VARCHAR"),
            ("'a😀é', -1", "String:é VARCHAR"),
            ("'abc', 'x'", Rejected),
            ("'abc'", Rejected),
        ]),
        ("array_slice", "list_slice",
        [
            ("'', 1, 1", EmptyText),
            ("NULL::VARCHAR, 1, 1", NullText),
            ("'a😀é', 2, 3", "String:😀é VARCHAR"),
            ("'abc', 1, 'x'", Rejected),
            ("'abc', 1", Rejected),
        ]),
        ("to_base64", "base64",
        [
            ("''::BLOB", EmptyText),
            ("NULL", NullText),
            ("encode('😀')", "String:8J+YgA== VARCHAR"),
            ("'text'", Rejected),
            (None, Rejected),
            ("'a', 'b'", Rejected),
        ]),
        ("hex", "to_hex",
        [
            ("''", EmptyText),
            ("NULL", NullText),
            ("'😀'", "String:F09F9880 VARCHAR"),
            ("-1", "String:FFFFFFFFFFFFFFFF VARCHAR"),
            ("[1]", Rejected),
            (None, Rejected),
        ]),
        ("bin", "to_binary",
        [
            ("''", EmptyText),
            ("NULL", NullText),
            ("'é'", "String:1100001110101001 VARCHAR"),
            ("5", "String:101 VARCHAR"),
            ("[1]", Rejected),
            (None, Rejected),
        ]),
        ("unhex", "from_hex",
        [
            ("''", "Blob: BLOB"),
            ("NULL", "null BLOB"),
            ("'F09F9880'", "Blob:F09F9880 BLOB"),
            ("'zz'", Rejected),
            ("1", Rejected),
            (None, Rejected),
        ]),
        ("unbin", "from_binary",
        [
            ("''", "Byte[]: BLOB"),
            ("NULL", "null BLOB"),
            ("'1111000010011111'", "Byte[]:F09F BLOB"),
            ("'012'", Rejected),
            ("1", Rejected),
            (None, Rejected),
        ]),
        ("format_bytes", "formatReadableSize pg_size_pretty",
        [
            ("NULL", NullText),
            ("0", "String:0 bytes VARCHAR"),
            ("1536", "String:1.5 KiB VARCHAR"),
            ("-1", "String:-1 byte VARCHAR"),
            ("'😀'", Rejected),
            ("''", Rejected),
            ("[1]", Rejected),
            (None, Rejected),
        ]),
        ("levenshtein", "editdist3",
        [
            ("'', ''", "Int64:0 BIGINT"),
            ("NULL, 'a'", "null BIGINT"),
            ("'a😀', 'ab'", "Int64:1 BIGINT"),
            ("'a', 1", Rejected),
            ("'a'", Rejected),
        ]),
        ("hamming", "mismatches",
        [
            ("'', ''", "Int64:0 BIGINT"),
            ("NULL, 'a'", "null BIGINT"),
            ("'a😀', 'ab'", "Int64:1 BIGINT"),
            ("'a', 'ab'", Rejected),
            ("'a'", Rejected),
        ]),
    ];

    /// <summary>Gets the names that the cases call.</summary>
    /// <returns>Canonical names and aliases.</returns>
    internal static IEnumerable<string> Names()
    {
        foreach (var (canonical, aliases, _) in Groups)
        {
            yield return canonical;
            foreach (var alias in aliases.Split(' '))
            {
                yield return alias;
            }
        }
    }

    /// <summary>Runs every case under the current culture.</summary>
    /// <param name="snapshot">Snapshot that evaluates the functions.</param>
    /// <returns>Number of compared alias calls and a description of each difference.</returns>
    internal static async Task<(int Compared, List<string> Differences)> CompareAsync(DatabaseSnapshot snapshot)
    {
        var compared = 0;
        var differences = new List<string>();
        foreach (var (canonical, aliases, calls) in Groups)
        {
            foreach (var (arguments, expected) in calls)
            {
                var (value, message) = await DescribeAsync(snapshot, canonical, arguments).ConfigureAwait(false);
                if (value != expected)
                {
                    differences.Add($"{canonical}({arguments}) returned {value}, expected {expected}.");
                }

                foreach (var alias in aliases.Split(' '))
                {
                    compared++;
                    var (other, reason) = await DescribeAsync(snapshot, alias, arguments).ConfigureAwait(false);

                    // A diagnostic may name the function as it was called.
                    reason = reason.Replace(alias.ToUpperInvariant(), canonical.ToUpperInvariant(), StringComparison.Ordinal);
                    if (other != value || reason != message)
                    {
                        differences.Add($"{alias}({arguments}) returned {other} {reason}, {canonical} returned {value} {message}.");
                    }
                }
            }
        }

        return (compared, differences);
    }

    /// <summary>Evaluates one call and its declared SQL type.</summary>
    /// <param name="snapshot">Snapshot that evaluates the function.</param>
    /// <param name="name">Function name.</param>
    /// <param name="arguments">SQL arguments.</param>
    /// <returns>Value with its CLR and SQL type or the exception type, and the diagnostic text.</returns>
    private static async Task<(string Value, string Message)> DescribeAsync(DatabaseSnapshot snapshot, string name, string arguments)
    {
        try
        {
            var sql = $"SELECT {name}({arguments}) AS v, typeof({name}({arguments})) AS t";
            var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
            return ($"{Render(row["v"])} {row["t"]}", string.Empty);
        }
        catch (Exception error) when (error is FormatException or InvalidCastException or OverflowException or InvalidOperationException)
        {
            return (error.GetType().Name, error.Message);
        }
    }

    /// <summary>Writes a value with its CLR type and without culture rules.</summary>
    /// <param name="value">Projected value.</param>
    /// <returns>Exact text.</returns>
    private static string Render(object? value) => value switch
    {
        null => "null",
        string text => $"String:{text}",
        byte[] bytes => $"Byte[]:{Convert.ToHexString(bytes)}",
        Blob blob => $"Blob:{Convert.ToHexString(blob.Bytes)}",
        IEnumerable list => $"List:[{Join(list)}]",
        _ => $"{value.GetType().Name}:{Convert.ToString(value, CultureInfo.InvariantCulture)}",
    };

    /// <summary>Joins list elements in order.</summary>
    /// <param name="list">Projected list.</param>
    /// <returns>Elements separated by commas.</returns>
    private static string Join(IEnumerable list)
    {
        var values = new List<object?>();
        foreach (var value in list)
        {
            values.Add(value);
        }

        return string.Join(',', values);
    }
}
