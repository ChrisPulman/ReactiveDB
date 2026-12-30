// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text;

namespace ReactiveDB;

/// <summary>Binds scalar expressions to reusable row accessors without runtime code generation.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="text">Expression without its alias.</param>
/// <param name="columns">Input bindings.</param>
/// <param name="predicate">Whether unknown identifiers are invalid predicate syntax.</param>
/// <param name="aggregate">Binder for reductions in group expressions.</param>
internal sealed partial class SqlExpression<T>(
    string text,
    Dictionary<string, Func<T, object?>> columns,
    bool predicate = false,
    Func<string, string?, Func<T, object?>>? aggregate = null)
{
    /// <summary>Scalar conversion that returns null on conversion failure.</summary>
    private const string TryCastFunction = "TRY_CAST";

    /// <summary>Maximum operand count per expression.</summary>
    private const int MaximumOperands = 256;

    /// <summary>Error for a nonconstant first operand.</summary>
    private const string ConstantError = "CONSTANT_OR_NULL requires a constant first operand.";

    /// <summary>Operations without a collation-aware matcher or nested value descriptor.</summary>
    private static readonly FrozenSet<string> OrdinalFunctions = new[]
    {
        "CONTAINS", "STARTS_WITH", "PREFIX", "ENDS_WITH", "SUFFIX", "INSTR",
        "STRPOS", "POSITION", "REPLACE", "LIKE_ESCAPE", "ILIKE_ESCAPE", "NOT_LIKE_ESCAPE",
        "NOT_ILIKE_ESCAPE", "REGEXP_MATCHES", "REGEXP_FULL_MATCH", "REGEXP_EXTRACT", "REGEXP_EXTRACT_ALL", "REGEXP_REPLACE",
        "STRING_SPLIT_REGEX", "STR_SPLIT_REGEX", "REGEXP_SPLIT_TO_ARRAY", "SPLIT", "STRING_SPLIT", "STR_SPLIT",
        "STRING_TO_ARRAY", "SPLIT_PART", "LIST_VALUE", "ARRAY_VALUE", "ROW", "LIST_CONTAINS",
        "ARRAY_CONTAINS", "LIST_HAS", "ARRAY_HAS", "LIST_POSITION", "ARRAY_POSITION", "LIST_INDEXOF",
        "ARRAY_INDEXOF", "JARO_SIMILARITY", "JARO_WINKLER_SIMILARITY", "JACCARD", "LEVENSHTEIN", "EDITDIST3",
        "DAMERAU_LEVENSHTEIN", "HAMMING", "MISMATCHES", "STRUCT_CONTAINS", "STRUCT_INDEXOF", "STRUCT_POSITION",
        "MAP_CONTAINS", "MAP_CONTAINS_ENTRY", "MAP_CONTAINS_VALUE", "MAP_EXTRACT", "MAP_EXTRACT_VALUE", "ELEMENT_AT",
        "LIST_PACK", "UNPIVOT_LIST", "LIST_APPEND", "ARRAY_APPEND", "ARRAY_PUSH_BACK", "ARRAY_PUSH_FRONT",
        "LIST_PREPEND", "ARRAY_PREPEND", "LIST_RESIZE", "ARRAY_RESIZE",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Volatile functions prohibited inside tolerant expressions.</summary>
    private static readonly FrozenSet<string> VolatileFunctions = new[]
    {
        "UUID", "UUIDV4", "UUIDV7", "GEN_RANDOM_UUID", "RANDOM", "SETSEED", "NEXTVAL", "CURRVAL", "SLEEP_MS",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Current lexical element.</summary>
    private string _current = string.Empty;

    /// <summary>Position following the current element.</summary>
    private int _offset;

    /// <summary>Bound on nesting and generated delegate depth.</summary>
    private int _remaining = MaximumOperands;

    /// <summary>Tracks tolerant expression binding scope.</summary>
    private int _tryDepth;

    /// <summary>Tracks binding of a logical type operand.</summary>
    private int _typeDepth;

    /// <summary>Tracks binding of a required constant expression.</summary>
    private int _constantDepth;

    /// <summary>Constant-scope depth at which each lambda parameter was introduced.</summary>
    private Dictionary<string, int>? _constantLocals;

    /// <summary>Gets the enclosing lateral scope for otherwise unresolved names.</summary>
    internal SqlCorrelation? Outer { get; init; }

    /// <summary>Gets the explicit output label for a whole-column name inspection.</summary>
    internal string? OutputAlias { get; init; }

    /// <summary>Gets an optional check that rejects references owned by a nearer scope.</summary>
    internal Func<string, bool>? LocalName { get; init; }

    /// <summary>Gets an optional hook for tracking column ownership while binding an operand.</summary>
    internal Action<string>? Reference { get; init; }

    /// <summary>Gets the current token shared with the predicate parser.</summary>
    internal string Current => _current;

    /// <summary>Gets the numeric operator before type inspection and batch lowering.</summary>
    private string BoundOperator => _current == "/" && SqlStatementLimits.Active.IntegerDivision ? "//" : _current;

    /// <summary>Checks whether an opening parenthesis encloses a complete Boolean group.</summary>
    /// <returns>True for a Boolean group, false for a scalar operand.</returns>
    internal bool IsGroup()
    {
        var end = SqlNesting.Close(text, _offset);
        return SqlGrammar.GroupEnd.IsMatch(text.AsSpan(end + 1));
    }

    /// <summary>Counts scalar factors and nested Boolean terms against one recursion limit.</summary>
    /// <exception cref="FormatException">The expression exceeds its complexity limit.</exception>
    internal void ConsumeTerm()
    {
        _remaining--;
        if (_remaining < 0)
        {
            throw new FormatException("SQL expression is too complex.") { Data = { [nameof(SqlDiagnosticCategory.ResourceLimit)] = true } };
        }
    }

    /// <summary>Reads one scalar operand up to a comparison or Boolean delimiter.</summary>
    /// <param name="embedded">Whether the caller shares the enclosing expression budget.</param>
    /// <returns>Bound selector.</returns>
    internal Func<T, object?> Operand(bool embedded)
    {
        if (!embedded)
        {
            _remaining = MaximumOperands;
        }

        return Expression(SqlGrammar.Extraction);
    }

    /// <summary>Parses the whole expression before reading any input.</summary>
    /// <returns>Result selector.</returns>
    internal Func<T, object?> Bind()
    {
        Advance();
        var selector = Value();
        Require(string.Empty);
        return selector;
    }

    /// <summary>Binds a schema expression with the same operand metadata as type inspection.</summary>
    /// <returns>Typed selector for a stored expression.</returns>
    internal Func<T, object?> BindWithMetadata()
    {
        _typeDepth = 1;
        return Bind();
    }

    /// <summary>Reads the next token without splitting quoted text.</summary>
    internal void Advance()
    {
        var rest = text.AsSpan(_offset).TrimStart();
        _current = SqlScalarToken.Read(rest);
        _offset = text.Length - rest.Length + _current.Length;
    }

    /// <summary>Resolves function arguments and arity during binding.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <param name="columns">Statement bindings.</param>
    /// <returns>Reusable function selector.</returns>
    /// <exception cref="FormatException">Invalid function or arity.</exception>
    private static Func<T, object?> Function(string name, List<Func<T, object?>> args, Dictionary<string, Func<T, object?>> columns) =>
        SqlConnectionRandom.Bind(name, args, columns) ?? BindScalar(name, args);

    /// <summary>Binds scalar calls without a connection-owned random stream.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Reusable scalar selector.</returns>
    private static Func<T, object?> BindScalar(string name, List<Func<T, object?>> args)
    {
        const int pair = 2;
        if (OrdinalFunctions.Contains(name))
        {
            SqlCollatedReader<T>.RequireUncollated(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(args));
        }

        if (name == "IFNULL" && args.Count == pair)
        {
            return SqlConditional<T>.Bind(args, row => args[0](row) ?? args[1](row));
        }

        if (name == "CREATE_SORT_KEY")
        {
            return SqlSortKey.Bind(args);
        }

        return name == "NEXTAFTER" && args.Count == pair
            ? SqlFinite.BindNextAfter(args)
            : BindSpecializedFunction(name, args);
    }

    /// <summary>Resolves specialized scalar families before the core functions.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Reusable function selector.</returns>
    private static Func<T, object?> BindSpecializedFunction(string name, List<Func<T, object?>> args) =>
        SqlEnumFunctions.Bind(name, args)
        ?? SqlUuid.Bind(name, args)
        ?? SqlValueHash.Bind(name, args)
        ?? SqlPrecision.Bind(name, args)
        ?? SqlDecimalMath.Bind(name, args)
        ?? SqlQuotient.Bind(name, args)
        ?? BindArithmeticAlias(name, args)
        ?? SqlDateParse.Bind(name, args)
        ?? SqlUtilityFunctions.Bind(name, args)
        ?? ScalarFunction(name, args);

    /// <summary>Binds named arithmetic to the corresponding operator kernel.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Arithmetic reader, or null for a different function.</returns>
    /// <exception cref="FormatException">Incorrect number of operands.</exception>
    private static Func<T, object?>? BindArithmeticAlias(string name, List<Func<T, object?>> args)
    {
        var operation = name switch
        {
            "ADD" => "+",
            "SUBTRACT" => "-",
            "MULTIPLY" => "*",
            _ => null,
        };
        if (operation is null)
        {
            return null;
        }

        const int pair = 2;
        if (args.Count != pair)
        {
            throw new FormatException($"{name} requires two operands.");
        }

        return SqlGetTypeMetadata.Binary(args[0], args[1], operation, row => SqlMath.Binary(args[0](row), args[1](row), operation), inspection: false);
    }

    /// <summary>Binds the core scalar function vocabulary.</summary>
    /// <param name="name">Normalized function.</param>
    /// <param name="args">Operands.</param>
    /// <returns>Bound reader.</returns>
    private static Func<T, object?> ScalarFunction(string name, List<Func<T, object?>> args)
    {
        const int pair = 2;
        if (args.Count == 1 && SqlUnaryFunctions.Unary.TryGetValue(name, out var unary))
        {
            return SqlCollectionDeclaration.BindUnary(name, args[0], unary);
        }

        return name switch
        {
            "PI" when args.Count == 0 => static _ => Math.PI,
            "ATAN2" when args.Count == pair => SqlDeclaredReader<T>.Bind(
                row => args[0](row) is { } y && args[1](row) is { } x ? Math.Atan2(SqlTrigonometry.Number(y), SqlTrigonometry.Number(x)) : null,
                "DOUBLE"),
            "STRFTIME" when args.Count == pair => row => SqlDateFormat.Format(args[0](row), args[1](row)),
            "CONCAT" when args.Count > 0 => row => Concatenate(args, row),
            "COALESCE" when args.Count > 0 => SqlConditional<T>.Bind(args, row => Coalesce(args, row)),

            "NULLIF" when args.Count == pair => NullIf(args[0], args[1]),
            _ => SqlScalarExtrema.OrInteger(name, args) ?? SqlMap.Bind(name, args) ?? SqlStruct.Bind(name, args) ?? SqlDateParts.Bind(name, args)
                ?? SqlTextSimilarity.Bind(name, args) ?? SqlText.Bind(name, args) ?? SqlList.Bind(name, args),
        };
    }

    /// <summary>Binds NULLIF with the comparison of its operands.</summary>
    /// <param name="value">Returned operand.</param>
    /// <param name="excluded">Operand that yields null when equal.</param>
    /// <returns>Conditional reader.</returns>
    private static Func<T, object?> NullIf(Func<T, object?> value, Func<T, object?> excluded)
    {
        var compare = SqlCollatedReader<T>.Compare(value, excluded, SqlComparison.Compare);
        return SqlConditional<T>.Bind([value], row =>
        {
            var first = value(row);
            return compare(first, excluded(row)) == 0 ? null : first;
        });
    }

    /// <summary>Concatenates non-null operands.</summary>
    /// <param name="args">Bound arguments.</param>
    /// <param name="row">Current row.</param>
    /// <returns>Combined text or a read-only list.</returns>
    private static object Concatenate(List<Func<T, object?>> args, T row)
    {
        StringBuilder? builder = null;
        List<object?>? list = null;
        foreach (var argument in args)
        {
            var value = argument(row);
            if (value is null)
            {
                continue;
            }

            if (value is System.Collections.IList and not byte[])
            {
                SqlListConcat.Validate(builder is not null);
                list ??= [];
                SqlListConcat.Append(list, SqlList.List(value));
            }
            else
            {
                SqlListConcat.Validate(list is not null);
                _ = (builder ??= new StringBuilder()).Append(SqlMath.Text(value));
            }
        }

        return list is null ? builder?.ToString() ?? string.Empty : list.AsReadOnly();
    }

    /// <summary>Evaluates only as many operands as necessary.</summary>
    /// <param name="args">Bound arguments.</param>
    /// <param name="row">Current row.</param>
    /// <returns>First non-null value.</returns>
    private static object? Coalesce(List<Func<T, object?>> args, T row)
    {
        foreach (var argument in args)
        {
            if (argument(row) is { } value)
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Recognizes group metadata functions and reductions.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether the group binder owns the call.</returns>
    private static bool IsReduction(string name) =>
        SqlGrammar.Reductions.Contains(name) || name.Equals("GROUPING", StringComparison.OrdinalIgnoreCase) || name.Equals("GROUPING_ID", StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognizes generated scalar query slot names.</summary>
    /// <param name="symbol">Lexical operand.</param>
    /// <returns>Whether the operand is an internal scalar slot.</returns>
    private static bool IsSubqueryOperand(string symbol)
    {
        const int delimiters = 2;
        return symbol.Length > delimiters && symbol[0] == '$' && symbol[^1] == '$' && symbol.AsSpan(1, symbol.Length - delimiters).IndexOfAnyExceptInRange('0', '9') < 0;
    }

    /// <summary>Reads a scalar and continues into a Boolean expression only when required.</summary>
    /// <returns>Bound value preserving SQL unknown as null.</returns>
    private Func<T, object?> Value()
    {
        Func<T, object?>? first = null;
        if (!Is("NOT"))
        {
            first = Expression(SqlGrammar.Extraction);
            if (!SqlGrammar.Operators.ContainsKey(_current) && !SqlGrammar.PredicateKeywords.Contains(_current))
            {
                return first;
            }
        }

        var test = new SqlPredicate<T>(this, SqlComparison.Values, true).Disjunction(first);
        return SqlProjectionReader<T>.Bind(row => SqlComparison.Box(test(row)), "BOOLEAN");
    }

    /// <summary>Applies operator precedence and left associativity.</summary>
    /// <param name="minimum">Lowest accepted binding strength.</param>
    /// <returns>Bound expression.</returns>
    private Func<T, object?> Expression(int minimum)
    {
        var result = Factor();
        while (true)
        {
            if (!SqlGrammar.Precedence.TryGetValue(_current, out var precedence) || precedence < minimum)
            {
                return result;
            }

            var left = result;
            var operation = BoundOperator;
            var scaleInterval = operation != _current;
            Advance();
            var right = Expression(precedence + 1);
            result = precedence switch
            {
                SqlGrammar.Bitwise => SqlStaticType.Attach<T>(
                    row => SqlBits.Binary(left(row), right(row), operation),
                    SqlOperatorType.Resolve(SqlStaticType.Of(left), SqlStaticType.Of(right), operation)),
                SqlGrammar.Extraction => SqlJsonRead.Arrow(left, right, operation),
                SqlGrammar.Exponentiation => SqlLogarithms.Bind("POWER", [left, right])!,
                _ => new SqlBinaryReader<T>(left, right, operation).Bind(scaleInterval),
            };
            if (operation == "||")
            {
                result = SqlMath.Concatenation(left, right, result);
            }
            else if (operation is "<->" or "<=>")
            {
                result = SqlDeclaredReader<T>.Bind(result, "DOUBLE");
            }
            else if (precedence >= SqlGrammar.Bitwise)
            {
                result = SqlGetTypeMetadata.Binary(left, right, operation, result, _typeDepth > 0);
            }
        }
    }

    /// <summary>Resolves unary operators, grouping, functions and atomic operands.</summary>
    /// <returns>Bound operand.</returns>
    /// <exception cref="FormatException">Invalid operand or excessive nesting.</exception>
    /// <exception cref="ArgumentException">Unknown column.</exception>
    private Func<T, object?> Primary()
    {
        ConsumeTerm();

        ValidateTryOperand();
        var symbol = _current;
        Advance();
        if (symbol == "~")
        {
            var operand = Expression(SqlGrammar.Additive);
            return SqlStaticType.Attach<T>(row => SqlBits.Complement(operand(row)), SqlOperatorType.Complement(SqlStaticType.Of(operand)));
        }

        if (symbol is "+" or "-")
        {
            var value = Factor();
            if (symbol == "-" && value.Target is SqlLiteralReader<T> { Value: { } number } && SqlComparison.IsNumber(number))
            {
                return new SqlLiteralReader<T>(SqlMath.Negate(number)).Read;
            }

            return symbol == "+" ? value : Negated(value);
        }

        if (symbol == "[")
        {
            return ListExpression();
        }

        if (symbol == "(")
        {
            var inner = Value();
            Require(")");
            return inner;
        }

        return CompletePrimary(symbol);
    }

    /// <summary>Retains numeric declarations when inspecting unary negation.</summary>
    /// <param name="value">Bound operand.</param>
    /// <returns>Negation with available inspection metadata.</returns>
    private Func<T, object?> Negated(Func<T, object?> value)
    {
        Func<T, object?> reader = row => SqlMath.Negate(value(row));
        var declaration = SqlTypeInspection.Declaration(value);
        return declaration is not null && (SqlFinite.IsFloating(declaration) || SqlGetTypeMetadata.IsDecimal(declaration)
            || (_typeDepth > 0 && (declaration == "NULL" || SqlTypeInfo.Describe(declaration).Radix is not null)))
            ? SqlDeclaredReader<T>.Bind(reader, declaration)
            : SqlProjectionReader<T>.Bind(reader, SqlOperatorType.Negated(SqlStaticType.Of(value)));
    }

    /// <summary>Resolves keyword and atomic primary expressions.</summary>
    /// <param name="symbol">First token.</param>
    /// <returns>Bound value.</returns>
    /// <exception cref="FormatException">Invalid literal.</exception>
    private Func<T, object?> CompletePrimary(string symbol)
    {
        if (symbol == "{")
        {
            return StructPack("{");
        }

        return _current == "{" && symbol.Equals("MAP", StringComparison.OrdinalIgnoreCase) ? MapLiteral() : KeywordPrimary(symbol);
    }

    /// <summary>Resolves keyword and scalar expressions.</summary>
    /// <param name="symbol">First token.</param>
    /// <returns>Bound selector.</returns>
    /// <exception cref="FormatException">Invalid typed literal.</exception>
    private Func<T, object?> KeywordPrimary(string symbol)
    {
        if (symbol.Equals("INTERVAL", StringComparison.OrdinalIgnoreCase))
        {
            var literal = _current == "(" || SqlGrammar.ScalarLiteral.IsMatch(_current);
            return literal || !columns.ContainsKey(symbol) ? IntervalExpression() : Atom(symbol);
        }

        if (symbol.Equals("CASE", StringComparison.OrdinalIgnoreCase))
        {
            return CaseExpression();
        }

        symbol = TimeZoneType(symbol);

        if (_current.StartsWith('\''))
        {
            var convert = SqlCast.Resolve(symbol);
            var literal = SqlConstants.ConvertLiteral(_current);
            Advance();
            if (convert.Target is SqlMissingType)
            {
                return new SqlCastReader<T>(new SqlLiteralReader<T>(literal).Read, convert, symbol, false).Read;
            }

            var value = convert(literal!) ?? throw new FormatException($"Invalid literal for {symbol}.");
            return new SqlLiteralReader<T>(value).Read;
        }

        return _current == "(" ? Call(symbol) : Atom(symbol);
    }

    /// <summary>Reads interval literals and dynamic unit quantities.</summary>
    /// <returns>Bound calendar interval.</returns>
    /// <exception cref="FormatException">Malformed interval.</exception>
    private Func<T, object?> IntervalExpression()
    {
        if (_current.StartsWith('\''))
        {
            var literal = SqlConstants.ConvertLiteral(_current);
            Advance();
            if (!SqlIntervalUnit.Supports(_current))
            {
                var value = SqlInterval.Convert(literal!) ?? throw new FormatException("Invalid interval literal.");
                return new SqlLiteralReader<T>(value).Read;
            }

            var convert = SqlIntervalUnit.Bind(_current);
            Advance();
            return new SqlLiteralReader<T>(convert(literal)).Read;
        }

        var operand = Factor();
        var unit = SqlIntervalUnit.Bind(_current);
        Advance();
        return SqlProjectionReader<T>.Bind(row => unit(operand(row)), SqlOperatorType.Interval);
    }

    /// <summary>Resolves a column reference or literal.</summary>
    /// <param name="symbol">Token spelling.</param>
    /// <returns>Value selector.</returns>
    /// <exception cref="ArgumentException">Unmapped column.</exception>
    /// <exception cref="FormatException">Malformed operand.</exception>
    private Func<T, object?> Atom(string symbol)
    {
        var column = Column(symbol);
        if (column is not null)
        {
            EnsureConstantColumn(symbol);
            Reference?.Invoke(symbol);
            return column;
        }

        if (!SqlGrammar.ScalarLiteral.IsMatch(symbol))
        {
            if (ContextAtom(symbol) is { } context)
            {
                EnsureConstant(SqlClock.Keyword(symbol) is not null);
                return context;
            }

            SqlJoinAmbiguity.Check(columns, symbol, predicate);
            var identifier = symbol.Length != 0 && (char.IsLetter(symbol[0]) || symbol[0] == '_');
            if (CaptureScope(identifier, symbol) is { } outer)
            {
                EnsureConstant(true);
                return outer.Capture<T>(symbol);
            }

            if (!predicate && identifier)
            {
                throw new ArgumentException($"Unknown mapped column '{SqlQuotedNames.DecodePath(symbol)}'.", "sql");
            }

            throw new FormatException($"Expected a column or literal, found '{SqlQuotedNames.DecodePath(symbol)}'.");
        }

        return new SqlLiteralReader<T>(SqlConstants.ConvertLiteral(symbol)).Read;
    }

    /// <summary>Resolves a column. A file can have a column named 2026, but only a quoted name reads it in a row filter.</summary>
    /// <param name="symbol">Token spelling.</param>
    /// <returns>Column reader, or null for a constant or an unknown name.</returns>
    private Func<T, object?>? Column(string symbol) =>
        predicate && aggregate is null && symbol is ['\'' or (>= '0' and <= '9'), ..] ? null : SqlStructReader<T>.Resolve(columns, symbol);

    /// <summary>Checks whether a missing name can be captured from an enclosing scope.</summary>
    /// <param name="identifier">Whether the token is an identifier.</param>
    /// <param name="symbol">Identifier text.</param>
    /// <returns>Whether capture is allowed.</returns>
    private SqlCorrelation? CaptureScope(bool identifier, string symbol) => identifier && LocalName?.Invoke(symbol) != true ? Outer : null;

    /// <summary>Reads a comma-separated function call.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Function selector.</returns>
    private Func<T, object?> Call(string name)
    {
        if (name.Equals("IF", StringComparison.OrdinalIgnoreCase))
        {
            return Conditional();
        }

        if (name.Equals("EXTRACT", StringComparison.OrdinalIgnoreCase))
        {
            return ExtractPart();
        }

        if ((name.Equals("DATE_PART", StringComparison.OrdinalIgnoreCase) || name.Equals("DATEPART", StringComparison.OrdinalIgnoreCase))
            && text.AsSpan(_offset).TrimStart().StartsWith('['))
        {
            return DatePartFields();
        }

        if (name.Equals("MAKE_TYPE", StringComparison.OrdinalIgnoreCase))
        {
            return MakeType();
        }

        return SqlStructEdit.Named(name) ? StructPack(name.ToUpperInvariant()) : OrdinaryCall(name);
    }

    /// <summary>Binds a constant list of calendar field names to a structured result.</summary>
    /// <returns>Record-valued date extraction.</returns>
    /// <exception cref="FormatException">Nonconstant or duplicate names.</exception>
    private Func<T, object?> DatePartFields()
    {
        Advance();
        Require("[");
        var names = new List<string>();
        if (_current != "]")
        {
            while (true)
            {
                if (!_current.StartsWith('\u0027'))
                {
                    throw new FormatException("Date part fields must be constant strings.");
                }

                names.Add((string)SqlConstants.ConvertLiteral(_current)!);
                Advance();
                if (_current != ",")
                {
                    break;
                }

                Advance();
            }
        }

        Require("]");
        Require(",");
        var input = Value();
        Require(")");
        return SqlDatePartFields.Bind(names, input);
    }

    /// <summary>Reads a calendar field followed by its source expression.</summary>
    /// <returns>Bound date-part function.</returns>
    /// <exception cref="FormatException">Malformed extraction syntax.</exception>
    private Func<T, object?> ExtractPart()
    {
        Advance();
        var field = _current;
        if (field.Length == 0)
        {
            throw new FormatException("Expected an extraction field.");
        }

        var unit = field[0] == '\'' ? (string)SqlConstants.ConvertLiteral(field)! : field;
        Advance();
        Require("FROM");
        var source = Value();
        Require(")");
        return SqlStaticType.Attach(SqlDateParts.Bind("DATE_PART", new List<Func<T, object?>> { _ => unit, source })!, SqlFunctionType.Part(unit, SqlStaticType.Of(source)));
    }

    /// <summary>Restricts constant-only calls to immutable functions.</summary>
    /// <param name="upper">Normalized name.</param>
    private void ValidateConstantFunction(string upper)
    {
        if (_constantDepth > 0)
        {
            EnsureConstant(VolatileFunctions.Contains(upper) || IsReduction(upper)
                || upper is "PERCENTILE_CONT" or "PERCENTILE_DISC" || SqlClock.Function(upper) is not null
                || SqlStatementBindings.Volatility(upper, columns) is ScalarVolatility.Stable or ScalarVolatility.Volatile);
        }
    }

    /// <summary>Reads an ordinary function call.</summary>
    /// <param name="name">Function.</param>
    /// <returns>Reader.</returns>
    private Func<T, object?> OrdinaryCall(string name)
    {
        var upper = name.ToUpperInvariant();
        ValidateTryFunction(upper);

        if (SqlPermissionContext.Current is { } permissions && upper is not ("CAST" or TryCastFunction))
        {
            permissions.Function(upper.Split(SqlSchemaNames.Separator)[0]);
        }

        ValidateConstantFunction(upper);

        var separator = name.IndexOf(SqlSchemaNames.Separator, StringComparison.Ordinal);
        if (separator >= 0 && SqlCatalogFunctions.UsesPath(upper[..separator]))
        {
            var context = name[(separator + 1)..].Split(SqlSchemaNames.Separator);
            return CatalogCall(upper[..separator], Array.AsReadOnly(SqlQuotedNames.Decode(context[1..])), context[0]);
        }

        return SqlCatalogFunctions.Supports(upper) ? CatalogCall(upper, SqlCatalogFunctions.SearchPath) : ContextCall(name, upper);
    }

    /// <summary>Resolves mapped columns and catalog keywords.</summary>
    /// <param name="symbol">Operand name.</param>
    /// <returns>Reader or null.</returns>
    private Func<T, object?>? ContextAtom(string symbol) => SqlClock.Keyword(symbol) is { } key ? columns[key] : SqlCatalogFunctions.Keyword<T>(symbol);

    /// <summary>Binds a catalog context function.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="path">Immutable path at binding time.</param>
    /// <param name="activeCatalog">Catalog captured during name binding.</param>
    /// <returns>Reader.</returns>
    private Func<T, object?> CatalogCall(string name, IReadOnlyList<string> path, string activeCatalog = SqlInformation.Catalog)
    {
        Advance();
        if (name == "IN_SEARCH_PATH")
        {
            var catalog = Value();
            Require(",");
            var schema = Value();
            Require(")");
            return SqlProjectionReader<T>.Bind(row => SqlCatalogFunctions.InSearchPath(path, catalog(row), schema(row), activeCatalog), "BOOLEAN");
        }

        if (name == "CURRENT_SCHEMAS")
        {
            var include = Value();
            Require(")");
            return SqlProjectionReader<T>.Bind(row => SqlCatalogFunctions.Schemas(path, include(row)), "VARCHAR[]");
        }

        Require(")");
        return SqlCatalogFunctions.Keyword<T>(name == "CURRENT_DATABASE" ? "CURRENT_CATALOG" : name)!;
    }

    /// <summary>Binds context and ordinary scalar calls.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="upper">Normalized function name.</param>
    /// <returns>Reader.</returns>
    private Func<T, object?> ContextCall(string name, string upper)
    {
        if (SqlClock.Function(upper) is { } key)
        {
            Advance();
            Require(")");
            return columns[key];
        }

        if (SqlLambda.Supports(upper))
        {
            return Lambda(upper);
        }

        if (SqlSequenceBindings.IsFunction(name))
        {
            return Counter(name);
        }

        if (upper is TryCastFunction or "CAST")
        {
            Advance();
            var input = Value();
            Require("AS");
            var converted = Cast(input, upper == TryCastFunction);
            Require(")");
            return converted;
        }

        return aggregate is not null && (IsReduction(name) || IsGroupCall(upper))
            ? aggregate(ReadReduction(upper), ReadFilter())
            : ReadOrdinary(upper);
    }

    /// <summary>Recognizes ordered sets and registered reductions.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <returns>Whether to delegate to the group binder.</returns>
    private bool IsGroupCall(string name) => name is "PERCENTILE_CONT" or "PERCENTILE_DISC"
        || SqlStatementBindings.Capture(columns)?.Aggregates.ContainsKey(name) == true;

    /// <summary>Binds a name inspection without evaluating its operand.</summary>
    /// <returns>Constant VARCHAR reader.</returns>
    private Func<T, object?> ReadAlias()
    {
        var whole = text[..(_offset - 1)].Trim().Equals("ALIAS", StringComparison.OrdinalIgnoreCase);
        Advance();
        var start = _offset - _current.Length;
        _ = Value();
        var end = _offset - _current.Length;
        Require(")");
        var operand = text[start..end].Trim();
        var label = columns.ContainsKey(operand)
            ? operand[(operand.LastIndexOf('.') + 1)..].Trim('"')
            : SqlAlias.Name(operand);
        if (_current.Length == 0 && whole && OutputAlias is { } output)
        {
            label = output;
        }

        return SqlDeclaredReader<T>.Bind(_ => label, "VARCHAR");
    }

    /// <summary>Binds a normal call in its tolerant scope.</summary>
    /// <param name="upper">Function name.</param>
    /// <returns>Bound reader.</returns>
    private Func<T, object?> ReadOrdinary(string upper)
    {
        if (upper == "ALIAS")
        {
            return ReadAlias();
        }

        Advance();
        if (upper == "POSITION")
        {
            return ReadPosition(upper);
        }

        var typeDepth = _typeDepth;
        _typeDepth += upper == "GET_TYPE" ? 1 : 0;
        var previous = _tryDepth;
        _tryDepth += upper == "TRY" ? 1 : 0;
        try
        {
            const int decimalScalePosition = 2;
            var constantIndex = upper == "DECIMAL_DIVISION" ? decimalScalePosition : -1;
            var arguments = upper switch
            {
                "CONSTANT_OR_NULL" => ConstantOrNullArguments(),
                _ when upper.EndsWith(".MATCH_BM25", StringComparison.Ordinal) => FullTextArguments(),
                _ => Arguments(")", constantIndex),
            };
            var reader = SqlFunctionType.Attach(upper, arguments, BindOrdinary(upper, arguments));
            return _typeDepth > 0 ? SqlGetTypeMetadata.Function(upper, reader) : reader;
        }
        finally
        {
            _tryDepth = previous;
            _typeDepth = typeDepth;
        }
    }

    /// <summary>Binds comma-separated and needle-in-text position calls.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <returns>Position reader.</returns>
    private Func<T, object?> ReadPosition(string name)
    {
        var first = Expression(SqlGrammar.Extraction);
        var reverse = Is("IN");
        Require(reverse ? "IN" : ",");
        var second = Value();
        Require(")");
        return SqlStaticType.Attach(Function(name, reverse ? [second, first] : [first, second], columns), "INTEGER");
    }

    /// <summary>Rejects volatile calls in tolerant scopes.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <exception cref="FormatException">Volatile child.</exception>
    private void ValidateTryFunction(string name)
    {
        if (_tryDepth > 0 && (VolatileFunctions.Contains(name) || SqlStatementBindings.Volatility(name, columns) == ScalarVolatility.Volatile))
        {
            throw new FormatException("TRY cannot contain a volatile function.");
        }
    }

    /// <summary>Rejects scalar queries and their rewritten internal operands.</summary>
    /// <exception cref="FormatException">Scalar subquery child.</exception>
    private void ValidateTryOperand()
    {
        if ((_tryDepth > 0 || _constantDepth > 0) && (_current.Equals("SELECT", StringComparison.OrdinalIgnoreCase) || IsSubqueryOperand(_current)))
        {
            throw new FormatException(_constantDepth > 0 ? ConstantError : "TRY cannot contain a scalar subquery.");
        }
    }

    /// <summary>Rejects a nonconstant construct in a constant-only scope.</summary>
    /// <param name="nonconstant">Whether the construct depends on a row or volatile state.</param>
    /// <exception cref="FormatException">A constant expression is required.</exception>
    private void EnsureConstant(bool nonconstant)
    {
        if (_constantDepth > 0 && nonconstant)
        {
            throw new FormatException(ConstantError);
        }
    }

    /// <summary>Checks whether a name is local to the active constant expression.</summary>
    /// <param name="symbol">Resolved name.</param>
    /// <returns>Whether the current scope introduced the lambda parameter.</returns>
    private bool IsConstantLocal(string symbol) =>
        _constantLocals is not null && _constantLocals.TryGetValue(symbol, out var depth) && depth == _constantDepth;

    /// <summary>Rejects a captured column when binding a constant expression.</summary>
    /// <param name="symbol">Resolved column name.</param>
    private void EnsureConstantColumn(string symbol)
    {
        if (_constantDepth > 0)
        {
            EnsureConstant(!IsConstantLocal(symbol));
        }
    }

    /// <summary>Resolves bitwise and implicit calendar arguments before ordinary scalar dispatch.</summary>
    /// <param name="name">Function identifier.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Scalar expression.</returns>
    /// <exception cref="FormatException">No active extension provides an extension function.</exception>
    private Func<T, object?> BindOrdinary(string name, List<Func<T, object?>> args)
    {
        const int pair = 2;
        EnsureConstant(name == "AGE" && args.Count == 1);
        if (name == "XOR" && args.Count == pair)
        {
            return SqlGetTypeMetadata.Binary(args[0], args[1], name, row => SqlBits.Binary(args[0](row), args[1](row), name), inspection: false);
        }

        if (SqlStatementBindings.Bind(name, args, columns) is { } service)
        {
            return service;
        }

        SqlStatementBindings.RequireExtension(name, columns);
        return SqlError.Bind(name, args) ?? (name == "AGE" && args.Count == 1 ? AgeToday(args[0]) : Function(name, args, columns));
    }

    /// <summary>Computes age from the UTC date captured by the transaction clock.</summary>
    /// <param name="source">Reference date or timestamp.</param>
    /// <returns>Symbolic calendar age.</returns>
    private Func<T, object?> AgeToday(Func<T, object?> source)
    {
        var today = columns[SqlClock.Function("TODAY")!];
        return row => SqlCalendarAge.Calculate(today(row), source(row));
    }

    /// <summary>Binds an ordinary list or a projection whose parameters follow its body.</summary>
    /// <returns>List constructor or comprehension reader.</returns>
    /// <exception cref="FormatException">Invalid comprehension signature or expression.</exception>
    private Func<T, object?> ListExpression()
    {
        var start = _offset - _current.Length;
        var offset = SqlComprehension.Find(text.AsSpan(start));
        if (offset < 0)
        {
            return BindScalar("LIST_VALUE", Arguments("]"));
        }

        var declaration = start + offset;
        var header = SqlComprehension.Header.Match(text, declaration, text.Length - declaration);
        if (!header.Success)
        {
            throw new FormatException("Expected FOR element [, index] IN list.");
        }

        var names = header.Groups["args"].Value.Split(',', StringSplitOptions.TrimEntries);
        var parser = LambdaScope(start, names, false);
        var projection = parser.Value();
        parser.Require("FOR");
        _remaining = parser._remaining;
        _offset = declaration + header.Length;
        Advance();
        var input = Value();
        Func<SqlLambda, object?>? filter = null;
        if (Is("IF"))
        {
            parser._offset = _offset;
            parser._remaining = _remaining;
            parser.Advance();
            filter = parser.Value();
            Resume(parser);
        }

        Require("]");
        Func<T, object?> read = row => input(row) is { } list ? SqlLambda.Apply(row, SqlList.List(list), filter ?? projection, filter is not null, projection) : null;
        return SqlLambda.BindList(read, input, projection, false);
    }

    /// <summary>Creates a nested lambda with the enclosing expression budget and correlation scope.</summary>
    /// <param name="start">First character of the body.</param>
    /// <param name="names">Local bindings.</param>
    /// <param name="reduce">Whether the first local is an accumulator.</param>
    /// <param name="element">Known source element declaration.</param>
    /// <returns>Parser positioned at the first token.</returns>
    private SqlExpression<SqlLambda> LambdaScope(int start, string[] names, bool reduce, string? element = null)
    {
        var scope = SqlLambda.Scope(columns, names, reduce, element);
        SqlStatementBindings.Capture(columns)?.Map(scope);
        var parser = new SqlExpression<SqlLambda>(text, scope)
        {
            _offset = start,
            _remaining = _remaining,
            _tryDepth = _tryDepth,
            _constantDepth = _constantDepth,
            _typeDepth = _typeDepth,
            _constantLocals = ConstantLocals(names),
            Outer = Outer,
            LocalName = LocalName,
            Reference = Reference is null ? null : symbol =>
            {
                if (!names.Contains(symbol, StringComparer.OrdinalIgnoreCase))
                {
                    Reference(symbol);
                }
            },
        };
        parser.Advance();
        return parser;
    }

    /// <summary>Copies visible constant-scope locals and adds the new lambda parameters.</summary>
    /// <param name="names">Names introduced by the lambda.</param>
    /// <returns>Local names and their binding depths, or null outside a constant scope.</returns>
    private Dictionary<string, int>? ConstantLocals(string[] names)
    {
        if (_constantDepth == 0)
        {
            return null;
        }

        var locals = _constantLocals is null
            ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, int>(_constantLocals, StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            locals[name] = _constantDepth;
        }

        return locals;
    }

    /// <summary>Continues after a nested lambda with the remaining operand budget.</summary>
    /// <param name="parser">Completed nested expression.</param>
    private void Resume(SqlExpression<SqlLambda> parser)
    {
        _offset = parser._offset;
        _remaining = parser._remaining;
        _current = parser.Current;
    }

    /// <summary>Binds a lambda in the same token stream and operand budget as its caller.</summary>
    /// <param name="name">Uppercase function identifier.</param>
    /// <returns>Bound list function.</returns>
    /// <exception cref="FormatException">Invalid lambda declaration.</exception>
    private Func<T, object?> Lambda(string name)
    {
        Advance();
        var input = Value();
        Require(",");
        var start = _offset - _current.Length;
        var header = SqlLambda.Header.Match(text, start, text.Length - start);
        if (!header.Success)
        {
            throw new FormatException("Expected a list lambda.");
        }

        var reduce = name.EndsWith("_REDUCE", StringComparison.Ordinal);
        var names = header.Groups["args"].Value.Split(',', StringSplitOptions.TrimEntries);
        var parser = LambdaScope(start + header.Length, names, reduce, SqlCollectionDeclaration.Element(input));
        var body = parser.Value();
        Resume(parser);
        Func<T, object?>? seed = null;
        if (reduce && _current == ",")
        {
            Advance();
            seed = Value();
        }

        Require(")");
        var filter = name.EndsWith("_FILTER", StringComparison.Ordinal);
        if (reduce)
        {
            Func<T, object?> read = row => input(row) is { } list ? SqlLambda.Reduce(row, SqlList.List(list), body, seed is not null, seed?.Invoke(row)) : null;
            return SqlLambda.BindReduce(read, input, body, seed);
        }

        Func<T, object?> result = row => input(row) is { } list ? SqlLambda.Apply(row, SqlList.List(list), body, filter) : null;
        return SqlLambda.BindList(result, input, body, filter);
    }

    /// <summary>Reads list elements or scalar function operands.</summary>
    /// <param name="close">Closing bracket or parenthesis.</param>
    /// <param name="constantIndex">Optional argument position requiring a constant expression.</param>
    /// <returns>Bound readers in source order.</returns>
    private List<Func<T, object?>> Arguments(string close, int constantIndex = -1)
    {
        var args = new List<Func<T, object?>>();
        if (_current != close)
        {
            args.Add(Value());
            while (_current == ",")
            {
                Advance();
                args.Add(args.Count == constantIndex ? ReadDecimalScaleArgument() : Value());
            }
        }

        Require(close);
        return args;
    }

    /// <summary>Binds and evaluates the constant scale for decimal division.</summary>
    /// <returns>Reader retaining the resulting constant value.</returns>
    /// <exception cref="FormatException">The scale depends on row input or a volatile operation.</exception>
    private Func<T, object?> ReadDecimalScaleArgument()
    {
        _constantDepth++;
        try
        {
            return new SqlLiteralReader<T>(Value()(default!)).Read;
        }
        catch (FormatException error) when (error.Message == ConstantError)
        {
            throw new FormatException(SqlDecimalMath.ScaleError, error);
        }
        finally
        {
            _constantDepth--;
        }
    }

    /// <summary>Reads the first argument in a constant-only binding scope.</summary>
    /// <returns>Bound readers in source order.</returns>
    private List<Func<T, object?>> ConstantOrNullArguments()
    {
        var args = new List<Func<T, object?>>();
        if (_current != ")")
        {
            _constantDepth++;
            try
            {
                args.Add(Value());
            }
            finally
            {
                _constantDepth--;
            }

            while (_current == ",")
            {
                Advance();
                args.Add(Value());
            }
        }

        Require(")");
        return args;
    }

    /// <summary>Resolves a sequence accessor bound to this statement.</summary>
    /// <param name="name">Function identifier.</param>
    /// <returns>Sequence value selector.</returns>
    /// <exception cref="FormatException">Invalid or unavailable counter argument.</exception>
    private Func<T, object?> Counter(string name)
    {
        Advance();
        var key = $"{name}({_current})";
        Advance();
        Require(")");
        var reader = columns.TryGetValue(key, out var accessor) ? accessor : throw new FormatException("Expected a bound sequence name.");
        return _typeDepth > 0 ? SqlDeclaredReader<T>.Bind(reader, "BIGINT") : reader;
    }

    /// <summary>Consumes the SQL clock time zone suffix.</summary>
    /// <param name="name">Initial type token.</param>
    /// <returns>Complete type name.</returns>
    private string TimeZoneType(string name)
    {
        if ((name.Equals("TIME", StringComparison.OrdinalIgnoreCase) || name.Equals("TIMESTAMP", StringComparison.OrdinalIgnoreCase)) && Is("WITH"))
        {
            Advance();
            Require("TIME");
            Require("ZONE");
            return $"{name.ToUpperInvariant()} WITH TIME ZONE";
        }

        return name;
    }

    /// <summary>Resolves the target once and converts non-null input at evaluation time.</summary>
    /// <param name="input">Source expression.</param>
    /// <param name="tolerant">Whether conversion failures return null.</param>
    /// <returns>Bound conversion.</returns>
    /// <exception cref="FormatException">The input does not fit the target.</exception>
    private Func<T, object?> Cast(Func<T, object?> input, bool tolerant)
    {
        var name = _current;
        if (IsCompositeTarget())
        {
            return CompositeCast(input, tolerant);
        }

        var numeric = Is("DECIMAL") || Is("NUMERIC");
        Advance();
        name = TimeZoneType(name);
        var scalar = numeric ? DecimalType(out name) : CharacterOrScalarType(name);
        var start = _offset - _current.Length;
        while (_current == "[")
        {
            Advance();
            if (_current != "]")
            {
                Advance();
            }

            Require("]");
        }

        var end = _offset - _current.Length;
        var convert = SqlListType.Bind(scalar, text.AsSpan(start, end - start), !tolerant);
        var declaration = start == end ? name : name + string.Concat(text[start..end].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return new SqlCastReader<T>(input, convert, declaration, tolerant).Read;
    }

    /// <summary>Reads optional decimal precision and scale.</summary>
    /// <param name="declaration">Canonical type including precision and scale.</param>
    /// <returns>Fixed point converter.</returns>
    private Func<object, object?> DecimalType(out string declaration)
    {
        var width = SqlCast.DefaultWidth;
        var scale = SqlCast.DefaultScale;
        if (Is("("))
        {
            Advance();
            if (!Is(")"))
            {
                width = Dimension();
                scale = 0;
                if (Is(","))
                {
                    Advance();
                    if (!Is(")"))
                    {
                        scale = Dimension();
                    }
                }
            }

            Require(")");
        }

        declaration = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DECIMAL({width},{scale})");
        return SqlCast.FixedPoint(width, scale);
    }

    /// <summary>Reads one nonnegative precision or scale.</summary>
    /// <returns>Decimal type parameter.</returns>
    /// <exception cref="FormatException">Missing or malformed type parameter.</exception>
    private int Dimension()
    {
        if (!int.TryParse(_current, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var dimension))
        {
            throw new FormatException("Expected an unsigned decimal type parameter.");
        }

        Advance();
        return dimension;
    }

    /// <summary>Reads aggregate arguments and an optional ordered-set clause.</summary>
    /// <param name="name">Uppercase function name.</param>
    /// <returns>Complete reduction expression without a local filter.</returns>
    private string ReadReduction(string name)
    {
        var end = SqlNesting.Close(text, _offset);
        var argument = text.AsSpan(_offset, end - _offset).Trim();
        _offset = end + 1;
        Advance();
        if (!Is("WITHIN"))
        {
            return argument.IsEmpty && name == "COUNT" ? "COUNT(*)" : $"{name}({argument})";
        }

        Advance();
        Require("GROUP");
        Require("(");
        Require("ORDER");
        Require("BY");
        var start = _offset - _current.Length;
        end = SqlNesting.Close(text, start);
        var order = text.AsSpan(start, end - start).Trim();
        _offset = end + 1;
        Advance();
        return $"{name}({argument}) WITHIN GROUP (ORDER BY {order})";
    }

    /// <summary>Consumes the optional predicate attached to a single aggregate call.</summary>
    /// <returns>Predicate text without the optional WHERE prefix, or null.</returns>
    private string? ReadFilter()
    {
        if (!_current.Equals("FILTER", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        Advance();
        Require("(");
        var start = _current.Equals("WHERE", StringComparison.OrdinalIgnoreCase) ? _offset : _offset - _current.Length;
        var end = SqlNesting.Close(text, start);
        var condition = text.AsSpan(start, end - start).Trim().ToString();
        _offset = end + 1;
        Advance();
        return condition;
    }

    /// <summary>Binds a simple or searched CASE, evaluating at most one result per row.</summary>
    /// <returns>Lazy branch selector.</returns>
    private Func<T, object?> CaseExpression()
    {
        var searched = Is("WHEN");
        var input = searched ? null : Value();
        var choices = new List<Func<T, object?, bool>>();
        var alternatives = new List<Func<T, object?>>();
        do
        {
            Require("WHEN");
            var matches = CaseCondition(input);
            Require("THEN");
            choices.Add(matches);
            alternatives.Add(Value());
        }
        while (Is("WHEN"));

        if (Is("ELSE"))
        {
            Advance();
            alternatives.Add(Value());
        }

        Require("END");
        return SqlConditional<T>.Bind(alternatives, row =>
        {
            var value = input?.Invoke(row);
            for (var i = 0; i < choices.Count; i++)
            {
                if (choices[i](row, value))
                {
                    return alternatives[i](row);
                }
            }

            return alternatives.Count == choices.Count ? null : alternatives[^1](row);
        });
    }

    /// <summary>Tests a predicate or compares the simple CASE input with a non-null candidate.</summary>
    /// <param name="input">Simple CASE input, or null for a searched CASE.</param>
    /// <returns>Branch condition.</returns>
    private Func<T, object?, bool> CaseCondition(Func<T, object?>? input)
    {
        if (input is null)
        {
            var condition = new SqlPredicate<T>(this, SqlComparison.Values, true).Disjunction();
            return (row, _) => condition(row) == true;
        }

        var candidate = Value();
        var compare = SqlCollatedReader<T>.Compare(input, candidate, SqlComparison.Compare);
        return (row, value) => value is not null && candidate(row) is { } other && compare(value, other) == 0;
    }

    /// <summary>Parses IF with a three-valued condition and two lazy alternatives.</summary>
    /// <returns>Conditional value selector.</returns>
    private Func<T, object?> Conditional()
    {
        Advance();
        var condition = new SqlPredicate<T>(this, SqlComparison.Values, true).Disjunction();
        Require(",");
        var positive = Value();
        Require(",");
        var negative = Value();
        Require(")");
        List<Func<T, object?>> branches = [positive, negative];
        return SqlConditional<T>.Bind(branches, row => branches[condition(row) == true ? 0 : 1](row));
    }

    /// <summary>Checks a delimiter or case-insensitive keyword.</summary>
    /// <param name="expected">Token spelling.</param>
    /// <returns>Whether the current token matches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool Is(string expected) => _current.Equals(expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks a mandatory delimiter.</summary>
    /// <param name="expected">Delimiter or end marker.</param>
    /// <exception cref="FormatException">Malformed expression.</exception>
    private void Require(string expected)
    {
        if (!Is(expected))
        {
            throw new FormatException($"Unexpected token '{SqlQuotedNames.Decode(_current)}'.");
        }

        Advance();
    }
}
