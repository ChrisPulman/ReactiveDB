// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data;

/// <summary>Reads the lexical structure of SQL Server scripts.</summary>
internal static class TransactSql
{
    /// <summary>Word that separates batches when it stands alone on a line.</summary>
    private const string Separator = "GO";

    /// <summary>Length of the marks around comments.</summary>
    private const int MarkLength = 2;

    /// <summary>Largest number of times a batch is repeated.</summary>
    private const int MaximumRepeat = 1_000_000;

    /// <summary>Replaces comments, literals and quoted names with spaces, keeping every position and line.</summary>
    /// <param name="sql">Script text.</param>
    /// <returns>Text of the same length that holds only words and symbols.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Mask(string sql) => string.Create(sql.Length, sql, static (target, source) =>
    {
        source.CopyTo(target);
        var position = 0;
        while (position < source.Length)
        {
            var end = Skip(source, position);
            for (var index = position; index < end; index++)
            {
                target[index] = source[index] is '\n' or '\r' ? source[index] : ' ';
            }

            position = Math.Max(end, position + 1);
        }
    });

    /// <summary>Splits a script at its GO lines.</summary>
    /// <param name="sql">Script text.</param>
    /// <returns>Batches that contain a word, with their number of executions.</returns>
    internal static List<(string Sql, int Repeat)> Batches(string sql)
    {
        var result = new List<(string Sql, int Repeat)>();
        var masked = Mask(sql);
        var start = 0;
        var line = 0;
        while (line < masked.Length)
        {
            var length = masked.AsSpan(line).IndexOf('\n');
            var end = length < 0 ? masked.Length : line + length + 1;
            if (Count(masked.AsSpan(line, end - line).Trim()) is { } repeat)
            {
                Add(start, line, repeat);
                start = end;
            }

            line = end;
        }

        Add(start, masked.Length, 1);
        return result;

        void Add(int from, int to, int repeat)
        {
            if (ProviderScript.HasWord(masked.AsSpan(from, to - from)))
            {
                result.Add((sql[from..to].Trim(), repeat));
            }
        }
    }

    /// <summary>Reads a separator line.</summary>
    /// <param name="line">Trimmed line.</param>
    /// <returns>The number of executions, or null when the line is not a separator.</returns>
    private static int? Count(ReadOnlySpan<char> line)
    {
        if (!line.StartsWith(Separator, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var rest = line[Separator.Length..];
        if (rest.IsEmpty)
        {
            return 1;
        }

        return char.IsWhiteSpace(rest[0]) && int.TryParse(rest.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count <= MaximumRepeat ? count : null;
    }

    /// <summary>Finds the end of a comment, literal or quoted name.</summary>
    /// <param name="sql">Script text.</param>
    /// <param name="position">Start of a token.</param>
    /// <returns>The position after the region, or the same position for ordinary text.</returns>
    private static int Skip(string sql, int position)
    {
        var rest = sql.AsSpan(position);
        return rest[0] switch
        {
            '\'' or '"' => Quoted(sql, position, rest[0]),
            '[' => Quoted(sql, position, ']'),
            '-' when rest.StartsWith("--", StringComparison.Ordinal) => rest.IndexOf('\n') is var end and >= 0 ? position + end : sql.Length,
            '/' when rest.StartsWith("/*", StringComparison.Ordinal) => Comment(sql, position),
            _ => position,
        };
    }

    /// <summary>Finds the end of a quoted region, in which a doubled closing mark is ordinary text.</summary>
    /// <param name="sql">Script text.</param>
    /// <param name="position">Opening mark.</param>
    /// <param name="closing">Closing mark.</param>
    /// <returns>The position after the closing mark.</returns>
    private static int Quoted(string sql, int position, char closing)
    {
        for (var index = position + 1; index < sql.Length; index++)
        {
            if (sql[index] != closing)
            {
                continue;
            }

            if (index + 1 == sql.Length || sql[index + 1] != closing)
            {
                return index + 1;
            }

            index++;
        }

        return sql.Length;
    }

    /// <summary>Finds the end of a comment, which can contain other comments.</summary>
    /// <param name="sql">Script text.</param>
    /// <param name="position">Opening mark.</param>
    /// <returns>The position after the closing mark.</returns>
    private static int Comment(string sql, int position)
    {
        var depth = 0;
        while (position < sql.Length - 1)
        {
            var change = (sql[position], sql[position + 1]) switch
            {
                ('/', '*') => 1,
                ('*', '/') => -1,
                _ => 0,
            };
            depth += change;
            position += change == 0 ? 1 : MarkLength;
            if (depth == 0)
            {
                return position;
            }
        }

        return sql.Length;
    }
}
