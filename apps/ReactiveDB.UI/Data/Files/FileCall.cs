// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>One call of a SQL function that reads files.</summary>
/// <param name="Function">Function name as written.</param>
/// <param name="Start">Offset of the first argument.</param>
/// <param name="End">Offset of the closing parenthesis.</param>
/// <param name="Path">The first path or pattern, or null when it is not a literal.</param>
/// <param name="IsPattern">Whether the path can match several files.</param>
/// <param name="IsSingle">Whether one file is the only argument.</param>
/// <param name="Options">Names of the options that follow.</param>
internal sealed record FileCall(string Function, int Start, int End, string? Path, bool IsPattern, bool IsSingle, IReadOnlySet<string> Options)
{
    /// <summary>Finds the calls in a statement.</summary>
    /// <param name="sql">One statement.</param>
    /// <returns>Calls in order of appearance.</returns>
    internal static List<FileCall> Find(string sql)
    {
        var calls = new List<FileCall>();
        var words = new SqlWords(sql);
        while (words.MoveNext())
        {
            if (!FileFunction.Contains(words.Current))
            {
                continue;
            }

            var start = words.Start + words.Current.Length;
            start += sql.AsSpan(start).IndexOfAnyExcept(" \t\r\n");
            if (start < sql.Length && sql[start] is '(' && Close(sql, start) is var end and >= 0)
            {
                calls.Add(Create(words.Current.ToString(), sql, start + 1, end));
            }
        }

        return calls;
    }

    /// <summary>Reads the arguments of a call.</summary>
    /// <param name="function">Function name.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="start">Offset of the first argument.</param>
    /// <param name="end">Offset of the closing parenthesis.</param>
    /// <returns>The call.</returns>
    private static FileCall Create(string function, string sql, int start, int end)
    {
        var arguments = sql.AsSpan(start, end - start);
        var options = Native.NativeWords.Set();
        var words = new SqlWords(arguments);
        while (words.MoveNext())
        {
            if (arguments[(words.Start + words.Current.Length)..].TrimStart().TrimStart(':') is ['=', ..])
            {
                _ = options.Add(words.Current.ToString());
            }
        }

        var first = arguments.Trim().TrimStart('[').TrimStart();
        if (first is not ['\'', ..])
        {
            return new(function, start, end, null, false, false, options);
        }

        var length = Quoted(first, 0);
        var text = first[1..(length - 1)].ToString().Replace("''", "'", StringComparison.Ordinal);
        var path = FilePattern.Single(text);
        var isSingle = path is not null && length == arguments.Trim().Length;
        return new(function, start, end, path ?? text, path is null, isSingle, options);
    }

    /// <summary>Finds the parenthesis that closes a call.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="start">Offset of the opening parenthesis.</param>
    /// <returns>Its offset, or -1 when it is missing.</returns>
    private static int Close(string sql, int start)
    {
        var depth = 0;
        for (var index = start; index < sql.Length; index++)
        {
            switch (sql[index])
            {
                case '(':
                {
                    depth++;
                    break;
                }

                case ')' when depth == 1:
                    return index;
                case ')':
                {
                    depth--;
                    break;
                }

                case '\'' or '"':
                {
                    index = Quoted(sql, index) - 1;
                    break;
                }
            }
        }

        return -1;
    }

    /// <summary>Finds the end of quoted text.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="start">Offset of the opening quote.</param>
    /// <returns>Offset after the closing quote.</returns>
    private static int Quoted(ReadOnlySpan<char> sql, int start)
    {
        var quote = sql[start];
        for (var index = start + 1; index < sql.Length; index++)
        {
            if (sql[index] != quote)
            {
                continue;
            }

            if (index + 1 == sql.Length || sql[index + 1] != quote)
            {
                return index + 1;
            }

            index++;
        }

        return sql.Length;
    }
}
