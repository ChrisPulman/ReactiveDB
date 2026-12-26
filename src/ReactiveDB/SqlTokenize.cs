// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Streams lexical SQL tokens without parsing or executing their contents.</summary>
/// <param name="text">Original SQL text.</param>
/// <param name="read">Optional text reader for a dependent scan.</param>
internal sealed class SqlTokenize(string text, Func<string>? read = null) : IAsyncEnumerable<(long Start, string Category, string Word)>
{
    /// <summary>Lexical forms in longest-match order, retaining otherwise unknown characters.</summary>
    private static readonly Regex Tokens = new(
        "(?<SPACE>\\s+)|"
        + "(?<COMMENT>--[^\\r\\n]*|/\\*)|"
        + "(?<DOLLAR>\\$(?:[a-zA-Z_][a-zA-Z_0-9]*)?\\$)|"
        + "(?<STRING_LITERAL>'(?:[^']|'')*')|"
        + "(?<IDENTIFIER>\"(?:[^\"]|\"\")*\"|[\\p{L}_\\p{Cs}][\\p{L}\\p{N}_$\\p{Cs}]*)|"
        + "(?<NUMBER_LITERAL>(?:[0-9]+(?:_[0-9]+)*(?:\\.(?:[0-9]+(?:_[0-9]+)*)?)?|\\.[0-9]+(?:_[0-9]+)*)(?:[eE][+-]?[0-9]+(?:_[0-9]+)*)?)|"
        + "(?<OPERATOR>::|:=|->>|->|<=>|<->|<=|>=|<>|!=|//|\\*\\*|&&|@>|<@|~~~|\\|\\||<<|>>|[+*/%<>=~!@#^&|`?:;,.()\\[\\]{}-])|"
        + "(?<UNKNOWN>[\\s\\S])",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Named lexical groups in matching precedence order.</summary>
    private static readonly string[] Categories = ["SPACE", "COMMENT", "DOLLAR", "STRING_LITERAL", "IDENTIFIER", "NUMBER_LITERAL", "OPERATOR", "UNKNOWN"];

    /// <summary>Grammar words recognized independently of spelling case.</summary>
    private static readonly FrozenSet<string> Keywords = (
        "SELECT FROM WHERE AS AND OR NOT NULL TRUE FALSE INSERT INTO VALUES UPDATE SET DELETE CREATE DROP TABLE ALTER JOIN INNER LEFT RIGHT FULL "
        + "OUTER CROSS ON USING GROUP BY HAVING ORDER ASC DESC LIMIT OFFSET UNION ALL DISTINCT INTERSECT EXCEPT WITH RECURSIVE CASE WHEN THEN ELSE END "
        + "CAST TRY_CAST IS IN BETWEEN LIKE ILIKE EXISTS OVER PARTITION ROWS RANGE PRECEDING FOLLOWING CURRENT ROW UNBOUNDED FILTER QUALIFY WINDOW "
        + "RETURNING PRIMARY KEY UNIQUE DEFAULT CHECK REFERENCES CONSTRAINT IF REPLACE VIEW DATABASE SCHEMA INDEX BEGIN COMMIT ROLLBACK TRANSACTION "
        + "EXPLAIN ANALYZE SHOW DESCRIBE DESC PIVOT UNPIVOT LATERAL NATURAL SEMI ANTI FETCH FIRST NEXT ONLY NULLS LAST TRUE FALSE BOOLEAN INTEGER "
        + "BIGINT VARCHAR DOUBLE DECIMAL DATE TIMESTAMP INTERVAL").Split(' ').ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the grammar words recognized by lexical tokenization.</summary>
    internal static FrozenSet<string> RecognizedKeywords => Keywords;

    /// <inheritdoc/>
    public async IAsyncEnumerator<(long Start, string Category, string Word)> GetAsyncEnumerator(CancellationToken cancellationToken)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var item in (read is null ? this : new SqlTokenize(read())).ReadTokens(cancellationToken))
        {
            yield return item;
        }
    }

    /// <summary>Binds a constant text argument and three declared output columns.</summary>
    /// <param name="statement">Source syntax.</param>
    /// <param name="right">Whether to bind the right source.</param>
    /// <param name="projection">Projection syntax.</param>
    /// <param name="queries">Bound subqueries.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Typed projected source.</returns>
    /// <exception cref="FormatException">Invalid argument or output alias count.</exception>
    internal static SqlResult Bind(Match statement, bool right, Match projection, SqlSubqueries? queries, CancellationToken token)
    {
        const int columnCount = 3;
        var groups = statement.Groups;
        var arguments = groups[right ? "rightArgs" : "args"].Value;
        var read = BindArgument(arguments, queries?.Outer);
        var alias = groups[right ? "rightColumn" : "column"].Value;
        var names = alias.Length == 0 ? ["start", "token_type", "word"] : SqlGrammar.Split(alias);
        if (names.Length != columnCount || names.ToFrozenSet(StringComparer.OrdinalIgnoreCase).Count != columnCount
            || groups[right ? "rightOrdinality" : "ordinality"].Success)
        {
            throw new FormatException("sql_tokenize requires three column aliases and does not accept ordinality.");
        }

        var columns = new Dictionary<string, Func<(long Start, string Category, string Word), object?>>(StringComparer.OrdinalIgnoreCase)
        {
            [names[0]] = SqlDeclaredReader<(long Start, string Category, string Word)>.Bind(static row => row.Start, "BIGINT"),
            [names[1]] = SqlDeclaredReader<(long Start, string Category, string Word)>.Bind(static row => row.Category, "VARCHAR"),
            [names[2]] = SqlDeclaredReader<(long Start, string Category, string Word)>.Bind(static row => row.Word, "VARCHAR"),
        };
        return SqlExtensions.Bind(new SqlTokenize(string.Empty, read), projection, columns, token, queries: queries);
    }

    /// <summary>Reads the shared lexical stream synchronously.</summary>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>Original lexical tokens.</returns>
    internal IEnumerable<(long Start, string Category, string Word)> ReadTokens(CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        long offset = 0;
        var position = 0;
        while (position < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var match = Tokens.Match(text, position);
            var word = match.Value;
            var categoryIndex = 0;
            while (!match.Groups[Categories[categoryIndex]].Success)
            {
                categoryIndex++;
            }

            var category = Categories[categoryIndex];
            if (word == "/*")
            {
                word = text[position..BlockEnd(position, cancellationToken)];
            }

            if (category == "DOLLAR")
            {
                var close = text.IndexOf(word, position + word.Length, StringComparison.Ordinal);
                word = text[position..(close < 0 ? text.Length : close + word.Length)];
                category = "STRING_LITERAL";
            }

            if (category != "SPACE")
            {
                yield return (offset, Keywords.Contains(word) ? "KEYWORD" : category, word);
            }

            offset += Encoding.UTF8.GetByteCount(word);
            position += word.Length;
        }
    }

    /// <summary>Captures constant text or binds a reader against the preceding row.</summary>
    /// <param name="arguments">Call argument text.</param>
    /// <param name="outer">Optional preceding row scope.</param>
    /// <returns>The text reader.</returns>
    /// <exception cref="FormatException">The argument is not one text expression.</exception>
    private static Func<string> BindArgument(string arguments, SqlCorrelation? outer)
    {
        if (outer is null)
        {
            var constant = ReadArgument(arguments);
            return () => constant;
        }

        var terms = SqlGrammar.Split(arguments);
        if (terms.Length != 1)
        {
            throw new FormatException("sql_tokenize requires exactly one text argument.");
        }

        var evaluate = new SqlExpression<int>(terms[0], [], predicate: true) { Outer = outer }.Bind();
        return () => evaluate(0) switch
        {
            null => string.Empty,
            string value => value,
            _ => throw new FormatException("sql_tokenize requires text or NULL."),
        };
    }

    /// <summary>Validates and evaluates the single constant text argument.</summary>
    /// <param name="text">Argument syntax.</param>
    /// <returns>Text to scan, with null represented by an empty source.</returns>
    /// <exception cref="FormatException">Invalid argument count or type.</exception>
    private static string ReadArgument(string text)
    {
        var arguments = SqlGrammar.Split(text);
        if (arguments.Length != 1)
        {
            throw new FormatException("sql_tokenize requires exactly one text argument.");
        }

        var value = new SqlExpression<int>(arguments[0], []).Bind()(0);
        if (value is not null and not string)
        {
            throw new FormatException("sql_tokenize requires text or NULL.");
        }

        return (string?)value ?? string.Empty;
    }

    /// <summary>Finds the end of a possibly nested or incomplete block comment.</summary>
    /// <param name="position">Opening delimiter position.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Exclusive comment end.</returns>
    private int BlockEnd(int position, CancellationToken token)
    {
        const int delimiterWidth = 2;
        var depth = 1;
        position += delimiterWidth;
        while (position < text.Length)
        {
            token.ThrowIfCancellationRequested();
            var remaining = text.AsSpan(position);
            if (remaining.StartsWith("/*"))
            {
                depth++;
                position += delimiterWidth;
            }
            else if (remaining.StartsWith("*/"))
            {
                position += delimiterWidth;
                depth--;
                if (depth == 0)
                {
                    return position;
                }
            }
            else
            {
                position++;
            }
        }

        return position;
    }
}
