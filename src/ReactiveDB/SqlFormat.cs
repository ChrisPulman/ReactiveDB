// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text;

namespace ReactiveDB;

/// <summary>Formats lexical SQL without executing the supplied statements.</summary>
internal static class SqlFormat
{
    /// <summary>Clause openings that receive their own line.</summary>
    private static readonly FrozenSet<string> Clauses = new[] { "FROM", "WHERE", "GROUP", "HAVING", "ORDER", "LIMIT", "RETURNING", "UNION" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Binds the formatting scalar.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound reader or null.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "FORMAT_SQL")
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException("format_sql requires one text argument.");
        }

        return row => Format(args[0](row), CancellationToken.None);
    }

    /// <summary>Normalizes keyword case and clause layout while retaining lexical boundaries.</summary>
    /// <param name="value">SQL text or null.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Formatted SQL or null.</returns>
    /// <exception cref="FormatException">The input is not text.</exception>
    internal static string? Format(object? value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (value is null)
        {
            return null;
        }

        if (value is not string text)
        {
            throw new FormatException("format_sql requires text or NULL.");
        }

        return Render(text, token);
    }

    /// <summary>Renders the validated text.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Formatted text.</returns>
    private static string Render(string text, CancellationToken token)
    {
        var result = new StringBuilder();
        long previousEnd = 0;
        var previous = string.Empty;
        var depth = 0;
        foreach (var item in new SqlTokenize(text).ReadTokens(token))
        {
            var word = item.Category == "KEYWORD" ? item.Word.ToUpperInvariant() : item.Word;
            AppendSeparator(result, previous, item.Start > previousEnd, IsClause(item.Category, word), depth);
            _ = result.Append(word);
            depth = NextDepth(word, depth);

            previousEnd = item.Start + Encoding.UTF8.GetByteCount(item.Word);
            previous = word;
        }

        return result.ToString();
    }

    /// <summary>Identifies clause openings.</summary>
    /// <param name="category">Lexical category.</param>
    /// <param name="word">Uppercase word.</param>
    /// <returns>Whether a clause begins here.</returns>
    private static bool IsClause(string category, string word) =>
        category == "KEYWORD" && Clauses.Contains(word);

    /// <summary>Tracks nesting indentation.</summary>
    /// <param name="word">Token.</param>
    /// <param name="depth">Current depth.</param>
    /// <returns>Next depth.</returns>
    private static int NextDepth(string word, int depth) => word switch
    {
        "(" => depth + 1,
        ")" => Math.Max(0, depth - 1),
        _ => depth,
    };

    /// <summary>Writes a safe lexical separator.</summary>
    /// <param name="result">Output.</param>
    /// <param name="previous">Previous token.</param>
    /// <param name="gap">Original whitespace exists.</param>
    /// <param name="clause">Clause opening.</param>
    /// <param name="depth">Nesting depth.</param>
    private static void AppendSeparator(StringBuilder result, string previous, bool gap, bool clause, int depth)
    {
        const int indentSize = 2;
        if (result.Length == 0)
        {
            return;
        }

        if (previous == ";" || previous.StartsWith("--", StringComparison.Ordinal) || clause)
        {
            _ = result.Append('\n').Append(' ', depth * indentSize);
        }
        else if (gap)
        {
            _ = result.Append(' ');
        }
    }
}
