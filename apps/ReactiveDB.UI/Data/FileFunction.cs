// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Recognizes SQL table functions that read local files.</summary>
internal static class FileFunction
{
    /// <summary>Supported functions.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Names = new HashSet<string>(
        [
            "read_csv", "read_csv_auto", "read_json", "read_json_auto", "read_ndjson", "read_ndjson_auto", "read_json_objects", "read_ndjson_objects",
            "read_parquet", "parquet_scan", "read_text", "read_blob", "glob",
        ],
        StringComparer.OrdinalIgnoreCase).GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Reports whether a word names a file function.</summary>
    /// <param name="word">Word in a query.</param>
    /// <returns>Whether it is one of them.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Contains(ReadOnlySpan<char> word) => Names.Contains(word);

    /// <summary>Reports whether a query calls a file function.</summary>
    /// <param name="sql">Query text.</param>
    /// <returns>Whether file access is required.</returns>
    internal static bool IsUsed(string sql)
    {
        var words = new SqlWords(sql);
        while (words.MoveNext())
        {
            if (Names.Contains(words.Current) && sql.AsSpan(words.Start + words.Current.Length).TrimStart() is ['(', ..])
            {
                return true;
            }
        }

        return false;
    }
}
