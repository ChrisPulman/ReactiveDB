// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Parses table value constructors and standalone literal projections.</summary>
internal ref struct SqlConstants
{
    /// <summary>Maximum nesting of VALUES list literals.</summary>
    internal const int MaximumListDepth = 128;

    /// <summary>Named struct constructor.</summary>
    private const string StructPack = "struct_pack";

    /// <summary>One input row for projections without a FROM clause.</summary>
    private static readonly int[] Singleton = [0];

    /// <summary>Recognizes one literal without consuming delimiters inside a quoted string.</summary>
    private static readonly Regex Literal = new(
        @"\A(?:\$[1-9]\d*\b|(?:(?:BLOB|BINARY|VARBINARY|BYTEA)\s*)'(?:[^']|'')*'|" + SqlStringLiteral.Pattern + @"|[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?|(?:NULL|TRUE|FALSE)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Starts a literal projection at a complete keyword.</summary>
    private static readonly Regex Selection = new(@"\ASELECT\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Reads one unquoted word.</summary>
    private static readonly Regex Word = new(
        @"\A\w+",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Locates unquoted clauses following a standalone projection.</summary>
    private static readonly Regex Clauses = new(
        """(?:"(?:[^"]|"")*")|'(?:[^']|'')*'|[()]|\b(?:FROM|WHERE|ORDER\s+BY|LIMIT|OFFSET|FETCH)\b""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Enclosing bindings for expressions inside a dependent VALUES operand.</summary>
    private SqlCorrelation? _outer;

    /// <summary>Clock for expressions in VALUES rows.</summary>
    private SqlClock? _clock;

    /// <summary>Query bindings for standalone VALUES expressions.</summary>
    private SqlSubqueries? _queries;

    /// <summary>Handle for direct insert expressions.</summary>
    private SqlConnectionRandom? _connection;

    /// <summary>Whether any field must run at enumeration time.</summary>
    private bool _deferred;

    /// <summary>Whether top-level VALUES cells can retain bound map readers.</summary>
    private bool _projection;

    /// <summary>Collations of explicitly collated VALUES columns by position.</summary>
    private Dictionary<int, SqlTextPolicy>? _policies;

    /// <summary>Position of the VALUES cell being read.</summary>
    private int _field;

    /// <summary>Unconsumed input starting at the next token.</summary>
    private ReadOnlySpan<char> _rest;

    /// <summary>Places a one-row input before optional result modifiers.</summary>
    /// <param name="body">Projection and trailing clauses.</param>
    /// <returns>Parsed query over one row.</returns>
    /// <exception cref="FormatException">Malformed source clause.</exception>
    internal static Match Standalone(ReadOnlySpan<char> body)
    {
        var depth = 0;
        foreach (var match in Clauses.EnumerateMatches(body))
        {
            var symbol = body[match.Index];
            if (symbol == '(')
            {
                depth++;
                continue;
            }

            if (symbol == ')')
            {
                depth--;
                continue;
            }

            if (depth != 0 || symbol is '\'' or '"')
            {
                continue;
            }

            if (body.Slice(match.Index, match.Length).Equals("FROM", StringComparison.OrdinalIgnoreCase))
            {
                if (SqlGrammar.IsDistinctPrefix(body[..match.Index]))
                {
                    continue;
                }

                throw new FormatException("Invalid FROM clause.");
            }

            return SqlGrammar.Parse($"SELECT {body[..match.Index]} FROM constants {body[match.Index..]}");
        }

        return SqlGrammar.Parse($"SELECT {body} FROM constants");
    }

    /// <summary>Parses and validates row widths before creating an asynchronous source.</summary>
    /// <param name="sql">Statement or set operand.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>Bound constant rows.</returns>
    /// <exception cref="FormatException">Malformed SQL.</exception>
    internal static SqlResult Parse(string sql, SqlSubqueries? queries, CancellationToken cancellationToken)
    {
        var parser = new SqlConstants { _rest = sql.AsSpan().TrimStart() };
        var verb = parser.Read(Word);
        if (verb.Equals("SELECT", StringComparison.OrdinalIgnoreCase))
        {
            var projection = parser._rest.TrimEnd();
            if (projection.EndsWith(';'))
            {
                projection = projection[..^1];
            }

            var statement = Standalone(projection);
            return SqlExtensions.Bind(Singleton.ToAsyncEnumerable(), statement, new Dictionary<string, Func<int, object?>>(), cancellationToken, queries: queries);
        }

        if (!verb.Equals("VALUES", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Expected SELECT or VALUES.");
        }

        parser._projection = true;
        parser._outer = queries?.Outer;
        parser._queries = queries;
        var rows = parser.ReadRows(false, cancellationToken);
        var columns = new Dictionary<string, Func<object?[], object?>>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < rows[0].Length; index++)
        {
            var ordinal = index;
            var read = SqlDeclaredReader<object?[]>.Bind(row => row[ordinal], ScalarColumn(rows, ordinal));
            columns.Add($"col{index}", SqlCollatedReader<object?[]>.Inherit(read, parser._policies?.GetValueOrDefault(ordinal) ?? default));
        }

        var query = SqlGrammar.Parse($"SELECT * FROM constants {parser._rest}");
        var source = rows.ToAsyncEnumerable();
        return SqlExtensions.Bind(parser._deferred ? source.Select(Evaluate) : source, query, columns, cancellationToken, queries: queries);
    }

    /// <summary>Reads a direct VALUES insert without building a SELECT pipeline.</summary>
    /// <param name="sql">Input after the insertion target.</param>
    /// <param name="context">Insertion statement and activated services.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Bound positional rows or null for a general query.</returns>
    internal static SqlResult? Insert(string sql, SqlWriteContext context, CancellationToken token)
    {
        const string verb = "VALUES";
        var input = sql.AsSpan().TrimStart();
        if (!input.StartsWith(verb, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var started = context.Transaction.Started;
        var bindings = context.Scope is { } scope ? scope.Bindings : context.Transaction.Basis.Extensions?.CaptureStatement().Bindings;
        var parser = new SqlConstants
        {
            _clock = SqlClock.Bind(sql, started),
            _connection = started.Connection,
            _queries = SqlSubqueries.Create(null, null, null, bindings),
            _rest = input[verb.Length..].TrimStart(),
        };
        var rows = parser.ReadRows(true, token);
        if (!parser._rest.IsEmpty)
        {
            return null;
        }

        var names = new string[rows[0].Length];
        var ordinals = new Dictionary<string, int>(names.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = $"col{index}";
            ordinals.Add(names[index], index);
        }

        var result = new SqlOutputRow[rows.Count];
        for (var index = 0; index < rows.Count; index++)
        {
            result[index] = new(ordinals, rows[index]);
        }

        return new(names, result.ToAsyncEnumerable());
    }

    /// <summary>Constructs a positional literal seed without first requiring unique expression labels.</summary>
    /// <param name="text">Anchor query.</param>
    /// <param name="names">Column list declared by the recursive relation.</param>
    /// <returns>A single row or null for a general query.</returns>
    /// <exception cref="FormatException">Duplicate output names.</exception>
    internal static SqlResult? Seed(string text, string names)
    {
        const string select = "SELECT";
        var input = text.AsSpan().Trim();
        if (names.Length == 0 || !Selection.IsMatch(input))
        {
            return null;
        }

        var parser = new SqlConstants { _rest = input[select.Length..].TrimStart() };
        var labels = names.Split(',', StringSplitOptions.TrimEntries);
        var values = new object?[labels.Length];
        var types = new string?[labels.Length];
        var positions = new Dictionary<string, int>(labels.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < labels.Length; index++)
        {
            if (!positions.TryAdd(labels[index], index))
            {
                throw new FormatException("Column names must be unique.");
            }

            if (index != 0 && !parser.Take(','))
            {
                return null;
            }

            if (!Literal.IsMatch(parser._rest))
            {
                return null;
            }

            values[index] = ConvertLiteral(parser.Read(Literal));
            types[index] = SqlTypeInspection.LiteralDeclaration(values[index]);
        }

        return parser._rest.IsEmpty
            ? new(labels, new[] { new SqlOutputRow(positions, values) }.ToAsyncEnumerable(), new(null, Match.Empty, types))
            : null;
    }

    /// <summary>Reads a list default and leaves any trailing constraints for the column parser.</summary>
    /// <param name="source">Declaration starting at an opening bracket.</param>
    /// <param name="literal">List spelling including brackets.</param>
    /// <returns>Parsed list.</returns>
    internal static object? ReadList(ReadOnlySpan<char> source, out string literal)
    {
        var parser = new SqlConstants { _rest = source };
        var value = parser.ReadContainer(0);
        literal = source[..(source.Length - parser._rest.Length)].TrimEnd().ToString();
        return value;
    }

    /// <summary>Checks whether the entire argument is one literal.</summary>
    /// <param name="text">Trimmed scalar expression.</param>
    /// <returns>Whether the literal parser can consume the whole input.</returns>
    internal static bool IsLiteral(ReadOnlySpan<char> text)
    {
        var matches = Literal.EnumerateMatches(text);
        return matches.MoveNext() && matches.Current.Length == text.Length;
    }

    /// <summary>Converts a recognized literal using invariant SQL syntax.</summary>
    /// <param name="token">Literal spelling.</param>
    /// <returns>Typed scalar value.</returns>
    /// <exception cref="FormatException">A binary literal is malformed or a parameter has no active typed binding.</exception>
    internal static object? ConvertLiteral(ReadOnlySpan<char> token)
    {
        if (token[0] == '$')
        {
            return BoundSqlParameters.Resolve(token);
        }

        if (token[0] == '\'')
        {
            return SqlStringLiteral.Read(token);
        }

        if (token[^1] == '\'')
        {
            var text = token[(token.IndexOf('\'') + 1)..^1].ToString().Replace("''", "'", StringComparison.Ordinal);
            return Blob.ConvertValue(text) ?? throw new FormatException("Invalid binary literal.");
        }

        if (token.Equals("NULL", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return bool.TryParse(token, out var boolean) ? boolean : ParseNumericLiteral(token);
    }

    /// <summary>Reads common ingestion fields without running the general literal matcher.</summary>
    /// <param name="source">Remaining VALUES input at the start of a field.</param>
    /// <returns>Literal prefix length, or zero for an expression or container.</returns>
    private static int ValueLiteralLength(ReadOnlySpan<char> source)
    {
        var length = PlainFieldLength(source);
        if (length > 0 && EndsField(source[length..].TrimStart()))
        {
            return length;
        }

        var matches = Literal.EnumerateMatches(source);
        return matches.MoveNext() ? matches.Current.Length : 0;
    }

    /// <summary>Locates the first closing quote or the end of an unsigned digit sequence.</summary>
    /// <param name="source">Unconsumed field and following delimiters.</param>
    /// <returns>Candidate width, or zero when the complete grammar is needed.</returns>
    private static int PlainFieldLength(ReadOnlySpan<char> source)
    {
        if (source.StartsWith('\''))
        {
            const int quotePairWidth = 2;
            var end = source[1..].IndexOf('\'');
            return end < 0 ? 0 : end + quotePairWidth;
        }

        var digits = source.IndexOfAnyExceptInRange('0', '9');
        return digits < 0 ? source.Length : digits;
    }

    /// <summary>Tests for the end of a value in a row, list or structure.</summary>
    /// <param name="remaining">Input following a field and any whitespace.</param>
    /// <returns>Whether a complete value can be consumed.</returns>
    private static bool EndsField(ReadOnlySpan<char> remaining) => remaining.IsEmpty || remaining[0] is ',' or ')' or ']';

    /// <summary>Parses integer, fixed-point, and exponent literals without losing exact decimal digits.</summary>
    /// <param name="token">Numeric token.</param>
    /// <returns>Boxed numeric value.</returns>
    /// <exception cref="FormatException">Invalid or unsupported fixed-point literal.</exception>
    private static object ParseNumericLiteral(ReadOnlySpan<char> token)
    {
        if (token.ContainsAny('e', 'E'))
        {
            return double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
        {
            return integer;
        }

        if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var wide))
        {
            return wide;
        }

        if (SqlExactDecimal.TryParse(token, out var coefficient, out var scale) && scale <= SqlExactDecimal.MaximumPrecision)
        {
            return SqlExactDecimal.CheckedBox(coefficient, (int)scale);
        }

        throw new FormatException("Invalid fixed-point numeric literal.");
    }

    /// <summary>Promotes declared MAP expressions without evaluating deferred readers during binding.</summary>
    /// <param name="rows">Private VALUES templates.</param>
    /// <param name="index">Positional column ordinal.</param>
    /// <returns>Common MAP declaration or null for an unsupported column.</returns>
    private static string? MapColumn(List<object?[]> rows, int index)
    {
        var common = "NULL";
        foreach (var row in rows)
        {
            if (row[index] is null)
            {
                continue;
            }

            if (row[index] is not Func<int, object?> read || SqlTypeInspection.Declaration(read) is not { } type || !SqlSetMap.IsMap(type))
            {
                return null;
            }

            common = SqlSetType.Common(common, type);
            if (common is null)
            {
                return null;
            }
        }

        PromoteMaps(rows, index, common);
        return common;
    }

    /// <summary>Wraps only map readers requiring conversion.</summary>
    /// <param name="rows">Private templates.</param>
    /// <param name="index">Projected column.</param>
    /// <param name="common">Target map declaration.</param>
    private static void PromoteMaps(List<object?[]> rows, int index, string common)
    {
        Func<object, object?>? convert = null;
        foreach (var row in rows)
        {
            if (row[index] is not Func<int, object?> read || SqlTypeInspection.Declaration(read) == common)
            {
                continue;
            }

            convert ??= SqlSetType.Converter(common);
            row[index] = (Func<int, object?>)new SqlCastReader<int>(read, convert, common, false).Read;
        }
    }

    /// <summary>Preserves scalar column declarations from literal values without executing deferred readers.</summary>
    /// <param name="rows">Private literal rows.</param>
    /// <param name="index">Column position.</param>
    /// <returns>Inferred declaration for a scalar column.</returns>
    private static string? ScalarColumn(List<object?[]> rows, int index)
    {
        object? previous = null;
        string? declaration = null;
        var mixed = false;
        foreach (var row in rows)
        {
            var value = row[index];
            if (value is null)
            {
                continue;
            }

            if (!SqlInferredType.IsScalar(value))
            {
                return value is Func<int, object?> ? MapColumn(rows, index) : null;
            }

            if (Unchanged(previous, value))
            {
                continue;
            }

            if (!Compatible(previous, value))
            {
                return null;
            }

            mixed |= previous is not null;
            previous = value;
            SqlInferredType inferred = default;
            inferred.Observe(value, 0);
            declaration = declaration is null ? inferred.Declaration() : SqlSetType.Common(declaration, inferred.Declaration());
        }

        if (mixed)
        {
            PromoteColumn(rows, index, SqlSetType.Converter(declaration!));
        }

        return declaration ?? "NULL";

        static bool Unchanged(object? left, object right) => left?.GetType() == right.GetType() && right is not (decimal or ExactDecimal);

        static bool Compatible(object? left, object right) => left is null || (SqlComparison.IsNumber(left) && SqlComparison.IsNumber(right));
    }

    /// <summary>Widens mixed literal cells before exposing the row constructor.</summary>
    /// <param name="rows">Private literal rows.</param>
    /// <param name="index">Target position.</param>
    /// <param name="convert">Bound conversion.</param>
    private static void PromoteColumn(List<object?[]> rows, int index, Func<object, object?> convert)
    {
        foreach (var row in rows)
        {
            row[index] = SqlSetPlan.ConvertCell(row[index], convert);
        }
    }

    /// <summary>Evaluates dependent cells in a private row without modifying the bound template.</summary>
    /// <param name="template">Constants and expression readers.</param>
    /// <returns>Row values for the current enclosing input.</returns>
    private static object?[] Evaluate(object?[] template)
    {
        var values = new object?[template.Length];
        for (var index = 0; index < template.Length; index++)
        {
            values[index] = template[index] is Func<int, object?> read ? read(0) : template[index];
        }

        return values;
    }

    /// <summary>Parses equal-width rows with one reusable field buffer.</summary>
    /// <param name="write">Allow deferred fields for SQL table inserts.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Owned arrays in source order.</returns>
    /// <exception cref="FormatException">Malformed or mismatched row.</exception>
    private List<object?[]> ReadRows(bool write, CancellationToken token)
    {
        var rows = new List<object?[]>();
        var fields = new List<object?>();
        do
        {
            token.ThrowIfCancellationRequested();
            if (!Take('('))
            {
                throw new FormatException("Expected an opening parenthesis.");
            }

            fields.Clear();
            do
            {
                var deferred = write ? SqlWriteValue.Read(ref _rest) : null;
                _field = fields.Count;
                fields.Add(deferred ?? ReadValue(0));
            }
            while (Take(','));

            if (!Take(')'))
            {
                throw new FormatException("Expected a closing parenthesis.");
            }

            if (rows.Count != 0 && fields.Count != rows[0].Length)
            {
                throw new FormatException("VALUES rows must have equal widths.");
            }

            rows.Add(fields.ToArray());
        }
        while (Take(','));

        return rows;
    }

    /// <summary>Reads a scalar or nested list in a VALUES row.</summary>
    /// <param name="depth">Current bracket depth.</param>
    /// <returns>A scalar or a read-only list.</returns>
    /// <exception cref="FormatException">Invalid list nesting or delimiter.</exception>
    private object? ReadValue(int depth)
    {
        var start = _rest;
        var length = ValueLiteralLength(start);
        object? value;
        if (length != 0)
        {
            _rest = start[length..].TrimStart();
            value = ConvertLiteral(start[..length]);
        }
        else if (_outer is null && (start.StartsWith('[') || start.StartsWith(StructPack, StringComparison.OrdinalIgnoreCase)))
        {
            value = ReadContainer(depth);
        }
        else
        {
            return ReadExpression(start, depth);
        }

        return EndsField(_rest) ? value : ReadExpression(start, depth);
    }

    /// <summary>Parses and evaluates one constant expression through the scalar binder.</summary>
    /// <param name="start">Input beginning at the expression.</param>
    /// <param name="depth">Enclosing list depth.</param>
    /// <returns>Evaluated value.</returns>
    private object? ReadExpression(ReadOnlySpan<char> start, int depth)
    {
        var length = SqlGrammar.FieldLength(start, depth);
        var columns = new Dictionary<string, Func<int, object?>>();
        _clock?.Map(columns);
        _queries?.Map(columns);
        if (_connection is not null)
        {
            columns[SqlConnectionRandom.Key] = _connection.Read;
        }

        var parser = new SqlExpression<int>(start[..length].TrimEnd().ToString(), columns, predicate: true) { Outer = _outer };
        var read = parser.Bind();
        AddPolicy(SqlCollatedReader<int>.Of(read), depth);
        _rest = start[length..].TrimStart();
        var declaration = SqlTypeInspection.Declaration(read);
        if (_outer is null && (!_projection || depth != 0 || declaration is null || !SqlSetMap.IsMap(declaration)))
        {
            return read(0);
        }

        _deferred = true;
        return read;
    }

    /// <summary>Gives a VALUES column the collation of its explicitly collated cells.</summary>
    /// <param name="policy">Collation of the cell or of an element inside it.</param>
    /// <param name="depth">Enclosing list depth.</param>
    private void AddPolicy(SqlTextPolicy policy, int depth)
    {
        for (var level = 0; level < depth; level++)
        {
            policy = policy.List();
        }

        if (!policy.IsDefined)
        {
            return;
        }

        _policies ??= [];
        _policies[_field] = SqlTextPolicy.Combine(_policies.GetValueOrDefault(_field), policy);
    }

    /// <summary>Reads a list or struct literal without a trailing expression.</summary>
    /// <param name="depth">Current bracket depth.</param>
    /// <returns>A literal or read-only collection.</returns>
    /// <exception cref="FormatException">Invalid list nesting or delimiter.</exception>
    private object? ReadContainer(int depth)
    {
        if (_rest.StartsWith(StructPack, StringComparison.OrdinalIgnoreCase))
        {
            return ReadStruct(depth);
        }

        _rest = _rest[1..].TrimStart();
        if (depth == MaximumListDepth)
        {
            throw new FormatException("List nesting limit exceeded.");
        }

        var values = new List<object?>();
        if (!Take(']'))
        {
            do
            {
                values.Add(ReadValue(depth + 1));
            }
            while (Take(','));

            if (!Take(']'))
            {
                throw new FormatException("Expected a closing bracket.");
            }
        }

        return values.AsReadOnly();
    }

    /// <summary>Parses a named struct literal within VALUES, including nested lists.</summary>
    /// <param name="depth">Combined container nesting.</param>
    /// <returns>Immutable fields.</returns>
    /// <exception cref="FormatException">Malformed or duplicate fields.</exception>
    private SqlStructValue ReadStruct(int depth)
    {
        SqlKeyComparer.CheckDepth(depth);
        if (!Read(Word).Equals(StructPack, StringComparison.OrdinalIgnoreCase) || !Take('('))
        {
            throw new FormatException("Expected STRUCT_PACK followed by an opening parenthesis.");
        }

        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        do
        {
            var name = SqlStruct.Name(Read(Word).ToString());
            if (!Take(':') || !Take('=') || !values.TryAdd(name, ReadValue(depth + 1)))
            {
                throw new FormatException("Expected a unique named struct field.");
            }
        }
        while (Take(','));

        return Take(')') ? new(values) : throw new FormatException("Expected a closing struct parenthesis.");
    }

    /// <summary>Consumes one required lexical element.</summary>
    /// <param name="pattern">Expected pattern.</param>
    /// <returns>Matched text.</returns>
    /// <exception cref="FormatException">Unexpected token.</exception>
    private ReadOnlySpan<char> Read(Regex pattern)
    {
        var matches = pattern.EnumerateMatches(_rest);
        if (!matches.MoveNext())
        {
            throw new FormatException("Expected an identifier or literal.");
        }

        var token = _rest[..matches.Current.Length];
        _rest = _rest[token.Length..].TrimStart();
        return token;
    }

    /// <summary>Consumes a delimiter when present.</summary>
    /// <param name="delimiter">Delimiter.</param>
    /// <returns>Whether the input advanced.</returns>
    private bool Take(char delimiter)
    {
        if (!_rest.StartsWith(delimiter))
        {
            return false;
        }

        _rest = _rest[1..].TrimStart();
        return true;
    }
}
