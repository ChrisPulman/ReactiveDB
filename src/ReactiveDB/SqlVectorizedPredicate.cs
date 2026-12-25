// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Column and literal comparisons joined by conjunctions and disjunctions, evaluated as batch selections.</summary>
/// <remarks>Selections stay in ascending physical order without repeats, so a disjunction merges two selections.</remarks>
internal sealed partial class SqlVectorizedPredicate
{
    /// <summary>Left operand of a conjunction or disjunction.</summary>
    private readonly SqlVectorizedPredicate? _left;

    /// <summary>Right operand of a conjunction or disjunction.</summary>
    private readonly SqlVectorizedPredicate? _right;

    /// <summary>Whether this node is a disjunction.</summary>
    private readonly bool _any;

    /// <summary>First scratch selection of a conjunction or disjunction.</summary>
    private readonly int _buffer;

    /// <summary>Compared numeric slot of a leaf.</summary>
    private readonly int _slot;

    /// <summary>Comparison of a leaf.</summary>
    private readonly VectorComparison _comparison;

    /// <summary>Right operand of a leaf.</summary>
    private readonly long _constant;

    /// <summary>Ordinal text constant, when this is a text leaf.</summary>
    private readonly string? _text;

    /// <summary>DOUBLE comparison, when this leaf reads a DOUBLE slot.</summary>
    private readonly SqlDoublePredicateFilter? _double;

    /// <summary>Constant-set membership for an IN or NOT IN leaf.</summary>
    private readonly SqlVectorMembership? _membership;

    /// <summary>Bound comparison between two stored columns.</summary>
    private readonly SqlPairSelection? _pair;

    /// <summary>Bound text pattern.</summary>
    private readonly SqlPatternSelection? _pattern;

    /// <summary>Required validity for IS NULL or IS NOT NULL.</summary>
    private readonly bool? _valid;

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class for column pairs.</summary>
    /// <param name="pair">Bound columns and comparison.</param>
    private SqlVectorizedPredicate(SqlPairSelection pair) => _pair = pair;

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class for pattern matching.</summary>
    /// <param name="slot">Text column slot.</param>
    /// <param name="pattern">Bound text matcher.</param>
    private SqlVectorizedPredicate(int slot, SqlPatternSelection pattern) => (_slot, _pattern) = (slot, pattern);

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class for membership.</summary>
    /// <param name="slot">Compared column slot.</param>
    /// <param name="membership">Bound constant set and null policy.</param>
    private SqlVectorizedPredicate(int slot, SqlVectorMembership membership) => (_slot, _membership) = (slot, membership);

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class for ordinal text.</summary>
    /// <param name="slot">Text slot.</param>
    /// <param name="comparison">SQL comparison operation.</param>
    /// <param name="text">Decoded constant.</param>
    private SqlVectorizedPredicate(int slot, VectorComparison comparison, string text) => (_slot, _comparison, _text) = (slot, comparison, text);

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class for a validity test.</summary>
    /// <param name="slot">Column slot.</param>
    /// <param name="valid">Whether a value must be present.</param>
    private SqlVectorizedPredicate(int slot, bool valid) => (_slot, _valid) = (slot, valid);

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class as a comparison.</summary>
    /// <param name="slot">Integer slot.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="constant">Constant operand.</param>
    private SqlVectorizedPredicate(int slot, VectorComparison comparison, long constant) => (_slot, _comparison, _constant) = (slot, comparison, constant);

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class for a DOUBLE comparison.</summary>
    /// <param name="slot">DOUBLE slot.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="constant">Typed numeric literal.</param>
    private SqlVectorizedPredicate(int slot, VectorComparison comparison, object constant) => (_slot, _comparison, _double) = (slot, comparison, new(constant));

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class as a conjunction or disjunction.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="any">Whether this is a disjunction.</param>
    /// <param name="buffer">First scratch selection.</param>
    private SqlVectorizedPredicate(SqlVectorizedPredicate left, SqlVectorizedPredicate right, bool any, int buffer) => (_left, _right, _any, _buffer) = (left, right, any, buffer);

    /// <summary>Gets or sets the optional arithmetic input preparation for this root predicate.</summary>
    internal SqlArithmeticSelection? Arithmetic { get; set; }

    /// <summary>Parses a WHERE clause of numeric comparisons with constants, BETWEEN, conjunctions, disjunctions and parentheses.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="resolve">Returns the integer slot of a column name, or a negative value.</param>
    /// <param name="buffers">Number of scratch selections the predicate needs.</param>
    /// <param name="real">Whether a resolved slot stores DOUBLE values.</param>
    /// <param name="textColumn">Whether a resolved slot stores ordinal text.</param>
    /// <param name="boolean">Whether a resolved slot stores Boolean values.</param>
    /// <param name="storage">Stored type used for temporal comparisons.</param>
    /// <returns>The predicate, or null when any part is unsupported.</returns>
    internal static SqlVectorizedPredicate? Parse(
        string text,
        Func<string, int> resolve,
        out int buffers,
        Func<int, bool>? real = null,
        Func<int, bool>? textColumn = null,
        Func<int, bool>? boolean = null,
        Func<int, SqlVectorizedKind>? storage = null)
    {
        var parser = new Parser(Tokenize(text), resolve, real, textColumn, boolean ?? (static _ => false), storage);
        var result = parser.Any();
        buffers = parser.Buffers;
        return parser.Complete ? result : null;
    }

    /// <summary>Prepares calculated operands and selects matching rows.</summary>
    /// <param name="scan">Typed source columns.</param>
    /// <param name="input">Outer selection or all rows.</param>
    /// <param name="destination">Selected indices.</param>
    /// <param name="scratch">Intermediate selections.</param>
    /// <param name="mode">Kernel mode.</param>
    /// <param name="context">Computed batch and input records for exceptional lanes.</param>
    /// <param name="token">Cancellation request.</param>
    /// <returns>Number of matches.</returns>
    internal int Select(
        SqlVectorizedScan scan,
        ReadOnlyMemory<int>? input,
        int[] destination,
        int[][] scratch,
        VectorExecution mode,
        (SqlComputedBatch? Batch, SqlRecord[]? Records) context,
        CancellationToken token)
    {
        var count = Arithmetic?.Evaluate(scan, context.Batch!, context.Records!, input, destination, token) ?? -1;
        return count < 0 ? Evaluate(scan, input, destination, scratch, mode, token) : count;
    }

    /// <summary>Selects the rows of the current batch that satisfy the predicate.</summary>
    /// <param name="scan">Current batch.</param>
    /// <param name="input">Candidate rows in ascending order, or null for every row.</param>
    /// <param name="destination">Receives selected rows; distinct from <paramref name="input"/>.</param>
    /// <param name="scratch">Scratch selections of this execution.</param>
    /// <param name="mode">Kernel implementation.</param>
    /// <param name="token">Cancels between chunks.</param>
    /// <returns>Number of selected rows.</returns>
    internal int Evaluate(SqlVectorizedScan scan, ReadOnlyMemory<int>? input, int[] destination, int[][] scratch, VectorExecution mode, CancellationToken token)
    {
        if (_left is null)
        {
            return EvaluateLeaf(scan, input, destination, mode, token);
        }

        if (_buffer < 0)
        {
            return SqlOrdinalTextSelection.Filter(scan.Texts(_left._slot), _left._text, _left._comparison, input, destination, token, (_right!._text!, _right._comparison));
        }

        var first = scratch[_buffer];
        var left = _left.Evaluate(scan, input, first, scratch, mode, token);
        if (!_any)
        {
            return _right!.Evaluate(scan, first.AsMemory(0, left), destination, scratch, mode, token);
        }

        var second = scratch[_buffer + 1];
        var right = _right!.Evaluate(scan, input, second, scratch, mode, token);
        return Union(first.AsSpan(0, left), second.AsSpan(0, right), destination);
    }

    /// <summary>Merges two ascending selections without repeats.</summary>
    /// <param name="first">First selection.</param>
    /// <param name="second">Second selection.</param>
    /// <param name="destination">Merged selection.</param>
    /// <returns>Merged length.</returns>
    private static int Union(ReadOnlySpan<int> first, ReadOnlySpan<int> second, Span<int> destination)
    {
        var i = 0;
        var j = 0;
        var count = 0;
        while (i < first.Length && j < second.Length)
        {
            var a = first[i];
            var b = second[j];
            destination[count] = Math.Min(a, b);
            count++;
            i += a <= b ? 1 : 0;
            j += b <= a ? 1 : 0;
        }

        first[i..].CopyTo(destination[count..]);
        count += first.Length - i;
        second[j..].CopyTo(destination[count..]);
        return count + second.Length - j;
    }

    /// <summary>Splits predicate text into identifiers, integers, comparison symbols and parentheses.</summary>
    /// <param name="text">Predicate text.</param>
    /// <returns>Tokens, or null when the text contains anything else.</returns>
    private static List<string>? Tokenize(string text)
    {
        var tokens = new List<string>();
        var index = 0;
        while (index < text.Length)
        {
            if (char.IsWhiteSpace(text[index]))
            {
                index++;
                continue;
            }

            var end = TokenEnd(text, index);
            if (end == index)
            {
                return null;
            }

            tokens.Add(text[index..end]);
            index = end;
        }

        return tokens;
    }

    /// <summary>Finds the end of the token starting at an index.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="start">First character of the token.</param>
    /// <returns>Index after the token, or <paramref name="start"/> for an unsupported character.</returns>
    private static int TokenEnd(string text, int start)
    {
        var symbol = text[start];
        var next = start + 1;
        if (symbol == '\'')
        {
            return StringEnd(text, start);
        }

        if (char.IsAsciiLetter(symbol) || symbol == '_')
        {
            return Skip(text, next, static c => char.IsAsciiLetterOrDigit(c) || c == '_');
        }

        return char.IsAsciiDigit(symbol) || (symbol is '-' or '+' or '.' && Next(text, next, char.IsAsciiDigit))
            ? NumberEnd(text, start)
            : SymbolEnd(text, symbol, start);
    }

    /// <summary>Finds the end of a quoted token with doubled quote escapes.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="start">Opening quote.</param>
    /// <returns>End index or the opening index for an unterminated token.</returns>
    private static int StringEnd(string text, int start)
    {
        var next = start + 1;
        while (next < text.Length)
        {
            var symbol = text[next];
            next++;
            if (symbol != '\'')
            {
                continue;
            }

            if (next < text.Length && text[next] == '\'')
            {
                next++;
                continue;
            }

            return next;
        }

        return start;
    }

    /// <summary>Reads a signed fixed-point or exponent numeric token.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="start">First numeric character.</param>
    /// <returns>Index after the numeric token.</returns>
    private static int NumberEnd(string text, int start)
    {
        var end = Skip(text, start + 1, static c => char.IsAsciiDigit(c) || c == '.');
        if (Next(text, end, static c => c is 'e' or 'E'))
        {
            end++;
            if (Next(text, end, static c => c is '+' or '-'))
            {
                end++;
            }

            end = Skip(text, end, char.IsAsciiDigit);
        }

        return end;
    }

    /// <summary>Finds the end of a comparison symbol or parenthesis.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="symbol">First character.</param>
    /// <param name="start">Index of <paramref name="symbol"/>.</param>
    /// <returns>Index after the token, or <paramref name="start"/> for an unsupported character.</returns>
    private static int SymbolEnd(string text, char symbol, int start)
    {
        var next = start + 1;
        const string glob = "~~~";
        if (text.AsSpan(start).StartsWith(glob, StringComparison.Ordinal))
        {
            return start + glob.Length;
        }

        if (symbol is '<' or '>' or '!')
        {
            return Next(text, next, static c => c is '=' or '>') ? next + 1 : next;
        }

        return symbol is '(' or ')' or '=' or ',' ? next : start;
    }

    /// <summary>Checks the character at an index, if any.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="index">Character index.</param>
    /// <param name="test">Character test.</param>
    /// <returns>Whether a character exists and passes the test.</returns>
    private static bool Next(string text, int index, Func<char, bool> test) => index < text.Length && test(text[index]);

    /// <summary>Advances past characters of one token.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="index">First unread character.</param>
    /// <param name="part">Whether a character continues the token.</param>
    /// <returns>Index after the token.</returns>
    private static int Skip(string text, int index, Func<char, bool> part)
    {
        while (Next(text, index, part))
        {
            index++;
        }

        return index;
    }

    /// <summary>Selects matching rows for a single predicate leaf.</summary>
    /// <param name="scan">Current batch.</param>
    /// <param name="input">Candidate rows in ascending order, or null for every row.</param>
    /// <param name="destination">Receives selected rows; distinct from <paramref name="input"/>.</param>
    /// <param name="mode">Kernel implementation.</param>
    /// <param name="token">Cancels between chunks.</param>
    /// <returns>Number of selected rows.</returns>
    private int EvaluateLeaf(SqlVectorizedScan scan, ReadOnlyMemory<int>? input, int[] destination, VectorExecution mode, CancellationToken token)
    {
        if (_function is not null)
        {
            return _function.Filter(scan, input, destination, token);
        }

        if (_pair is not null)
        {
            return _pair.Filter(scan, input, destination, mode, token);
        }

        if (_pattern is not null)
        {
            return _pattern.Filter(scan.Texts(_slot), input, destination, token);
        }

        if (_membership is not null)
        {
            return _membership.Filter(scan, _slot, input, destination, token);
        }

        if (_valid.HasValue)
        {
            return scan.FilterValidity(_slot, _valid.Value, input, destination, token);
        }

        if (_text is not null)
        {
            return SqlOrdinalTextSelection.Filter(scan.Texts(_slot), _text, _comparison, input, destination, token);
        }

        return _double is not null
            ? _double.Filter(new(scan.Doubles(_slot), input), _comparison, mode, destination, token)
            : VectorOperators.Filter<long, Int64VectorKernel>(new(scan.Integers(_slot), input), _comparison, _constant, mode, destination, token);
    }

    /// <summary>Recursive descent over predicate tokens that records the first failure instead of throwing.</summary>
    /// <param name="tokens">Predicate tokens, or null when tokenizing failed.</param>
    /// <param name="resolve">Integer slot lookup.</param>
    /// <param name="real">Whether a resolved slot stores DOUBLE values.</param>
    /// <param name="textColumn">Whether a resolved slot stores ordinal text.</param>
    /// <param name="boolean">Whether a resolved slot stores Boolean values.</param>
    /// <param name="storage">Stored type used for temporal comparisons.</param>
    private sealed partial class Parser(
        List<string>? tokens,
        Func<string, int> resolve,
        Func<int, bool>? real,
        Func<int, bool>? textColumn,
        Func<int, bool> boolean,
        Func<int, SqlVectorizedKind>? storage)
    {
        /// <summary>Deepest supported parenthesis nesting.</summary>
        private const int MaximumDepth = 64;

        /// <summary>Scratch selections of a disjunction.</summary>
        private const int DisjunctionBuffers = 2;

        /// <summary>Comparison of each symbol with the column on the left, and with the constant on the left.</summary>
        private static readonly Dictionary<string, (VectorComparison Plain, VectorComparison Swapped)> Comparisons = new(StringComparer.Ordinal)
        {
            ["="] = (VectorComparison.Equal, VectorComparison.Equal),
            ["<>"] = (VectorComparison.NotEqual, VectorComparison.NotEqual),
            ["!="] = (VectorComparison.NotEqual, VectorComparison.NotEqual),
            ["<"] = (VectorComparison.Less, VectorComparison.Greater),
            ["<="] = (VectorComparison.LessOrEqual, VectorComparison.GreaterOrEqual),
            [">"] = (VectorComparison.Greater, VectorComparison.Less),
            [">="] = (VectorComparison.GreaterOrEqual, VectorComparison.LessOrEqual),
        };

        /// <summary>Tokens being parsed.</summary>
        private readonly List<string> _tokens = tokens ?? [];

        /// <summary>Next token.</summary>
        private int _position;

        /// <summary>Open parentheses.</summary>
        private int _depth;

        /// <summary>Whether any part is unsupported.</summary>
        private bool _failed = tokens is null;

        /// <summary>Gets the scratch selections reserved so far.</summary>
        internal int Buffers { get; private set; }

        /// <summary>Gets a value indicating whether every token formed a supported predicate.</summary>
        internal bool Complete => !_failed && _position == _tokens.Count;

        /// <summary>Parses disjunctions, the loosest operator.</summary>
        /// <param name="negated">Whether to push logical negation through this expression.</param>
        /// <returns>Predicate.</returns>
        internal SqlVectorizedPredicate Any(bool negated = false)
        {
            var left = All(negated);
            while (Take("OR"))
            {
                left = Combine(left, All(negated), !negated);
            }

            return left;
        }

        /// <summary>Checks whether a token can name a column instead of a literal constant.</summary>
        /// <param name="operand">Right operand.</param>
        /// <returns>Whether to attempt column binding.</returns>
        private static bool IsColumnCandidate(string operand) =>
            operand.Length != 0 && (char.IsAsciiLetter(operand[0]) || operand[0] == '_')
            && !operand.Equals("NULL", StringComparison.OrdinalIgnoreCase)
            && !operand.Equals("TRUE", StringComparison.OrdinalIgnoreCase)
            && !operand.Equals("FALSE", StringComparison.OrdinalIgnoreCase);

        /// <summary>Reads an integer constant token.</summary>
        /// <param name="token">Identifier, integer or symbol token.</param>
        /// <param name="value">Parsed value.</param>
        /// <returns>Whether the token is an integer in the 64-bit range.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static bool Integer(string token, out long value) => long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

        /// <summary>Reads a numeric literal while preserving its SQL type.</summary>
        /// <param name="text">Literal token.</param>
        /// <returns>Number, or null for an unsupported token.</returns>
        private static object? Number(string text)
        {
            if (text.StartsWith('#') && double.TryParse(text.AsSpan(1), NumberStyles.Float, CultureInfo.InvariantCulture, out var special))
            {
                return special;
            }

            if (text.Length == 0 || !NumericStart(text[0]))
            {
                return null;
            }

            try
            {
                var number = SqlConstants.ConvertLiteral(text);
                return number is int or long or decimal or double ? number : null;
            }
            catch (OverflowException)
            {
                return null;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        /// <summary>Identifies the first character of a numeric literal.</summary>
        /// <param name="value">Character.</param>
        /// <returns>Whether it can start a number.</returns>
        private static bool NumericStart(char value) => char.IsAsciiDigit(value) || value is '-' or '+' or '.';

        /// <summary>Maps a comparison symbol, optionally with its operands swapped.</summary>
        /// <param name="symbol">Comparison symbol.</param>
        /// <param name="swapped">Whether the constant is on the left.</param>
        /// <returns>Comparison, or null for any other token.</returns>
        private static VectorComparison? Comparison(string symbol, bool swapped)
        {
            if (!Comparisons.TryGetValue(symbol, out var pair))
            {
                return null;
            }

            return swapped ? pair.Swapped : pair.Plain;
        }

        /// <summary>Complements a comparison while preserving null rejection.</summary>
        /// <param name="comparison">Original comparison.</param>
        /// <returns>The opposite comparison.</returns>
        private static VectorComparison Opposite(VectorComparison comparison) => comparison switch
        {
            VectorComparison.Equal => VectorComparison.NotEqual,
            VectorComparison.NotEqual => VectorComparison.Equal,
            VectorComparison.Less => VectorComparison.GreaterOrEqual,
            VectorComparison.LessOrEqual => VectorComparison.Greater,
            VectorComparison.Greater => VectorComparison.LessOrEqual,
            _ => VectorComparison.Less,
        };

        /// <summary>Recognizes a literal in the left operand position.</summary>
        /// <param name="first">First operand.</param>
        /// <returns>Whether a reversed comparison is required.</returns>
        private static bool IsConstant(string first) =>
            first.StartsWith('@') || Number(first) is not null || first.StartsWith('\'') || first.Equals("NULL", StringComparison.OrdinalIgnoreCase) || BooleanLiteral(first, out _);

        /// <summary>Parses conjunctions.</summary>
        /// <param name="negated">Whether to push logical negation through this expression.</param>
        /// <returns>Predicate.</returns>
        private SqlVectorizedPredicate All(bool negated)
        {
            var left = Unit(negated);
            while (Take("AND"))
            {
                left = Combine(left, Unit(negated), negated);
            }

            return left;
        }

        /// <summary>Parses a parenthesized predicate or one comparison.</summary>
        /// <param name="negated">Whether to complement the predicate.</param>
        /// <returns>Predicate.</returns>
        private SqlVectorizedPredicate Unit(bool negated)
        {
            while (Take("NOT"))
            {
                negated = !negated;
            }

            if (!Take("("))
            {
                return Compare(negated);
            }

            _depth++;
            _failed |= _depth > MaximumDepth;
            var inner = _failed ? Compare(negated) : Any(negated);
            _depth--;
            _failed |= !Take(")");
            return inner;
        }

        /// <summary>Combines operands after pushing a logical negation into their leaves.</summary>
        /// <param name="left">First operand.</param>
        /// <param name="right">Second operand.</param>
        /// <param name="any">Whether the resulting operation is OR.</param>
        /// <returns>The combined selection.</returns>
        private SqlVectorizedPredicate Combine(SqlVectorizedPredicate left, SqlVectorizedPredicate right, bool any) =>
            any ? new(left, right, true, Reserve(DisjunctionBuffers)) : Conjoin(left, right);

        /// <summary>Combines two comparisons on the same text slot without an intermediate selection.</summary>
        /// <param name="left">First operand.</param>
        /// <param name="right">Second operand.</param>
        /// <returns>Conjunction with a negative scratch index for a fused text scan.</returns>
        private SqlVectorizedPredicate Conjoin(SqlVectorizedPredicate left, SqlVectorizedPredicate right)
        {
            var fused = left._text is not null && right._text is not null && left._slot == right._slot;
            return new(left, right, false, fused ? -1 : Reserve(1));
        }

        /// <summary>Parses comparisons and range tests with column or literal operands.</summary>
        /// <param name="negated">Whether to complement the leaf operation.</param>
        /// <returns>Predicate.</returns>
        private SqlVectorizedPredicate Compare(bool negated)
        {
            var first = Literal();
            if (Take("("))
            {
                return TextFunction(first, negated);
            }

            var swapped = IsConstant(first);
            if (Take("IS"))
            {
                return Identity(first, swapped, negated);
            }

            if (swapped)
            {
                return Binary(first, true, negated);
            }

            if (BooleanBare(first, negated) is { } bare)
            {
                return bare;
            }

            var postfix = Take("NOT");
            var inverse = negated ^ postfix;
            if (Take("IN"))
            {
                return Membership(resolve(first), inverse);
            }

            if (Take("BETWEEN"))
            {
                return Between(resolve(first), inverse);
            }

            if (Pattern(first, inverse) is { } pattern)
            {
                return pattern;
            }

            _failed |= postfix;
            return Binary(first, false, negated);
        }

        /// <summary>Combines validity and comparison selections for two-valued SQL identity tests.</summary>
        /// <param name="first">First operand.</param>
        /// <param name="swapped">Whether the literal came first.</param>
        /// <param name="negated">Whether to complement this test.</param>
        /// <returns>Identity predicate or a failed placeholder.</returns>
        private SqlVectorizedPredicate Identity(string first, bool swapped, bool negated)
        {
            var inverse = Take("NOT") ^ negated;
            if (!Take("DISTINCT"))
            {
                var column = resolve(first);
                if (TruthIdentity(column, inverse) is { } truth)
                {
                    return truth;
                }

                _failed |= !Take("NULL") || column < 0;
                return new(column, inverse);
            }

            _failed |= !Take("FROM");
            var slot = resolve(swapped ? Next() : first);
            var literal = swapped ? first : Literal();
            if (literal.Equals("NULL", StringComparison.OrdinalIgnoreCase))
            {
                _failed |= slot < 0;
                return new(slot, !inverse);
            }

            var operation = inverse ? VectorComparison.Equal : VectorComparison.NotEqual;
            if (Pair(slot, operation, literal, true) is { } pair)
            {
                return pair;
            }

            var comparison = Leaf(slot, operation, literal);
            return inverse ? comparison : Combine(comparison, new(slot, false), true);
        }

        /// <summary>Reads a comparison in either operand order.</summary>
        /// <param name="first">First operand.</param>
        /// <param name="swapped">Whether the literal comes first.</param>
        /// <param name="negated">Whether to invert the comparison.</param>
        /// <returns>Comparison leaf.</returns>
        private SqlVectorizedPredicate Binary(string first, bool swapped, bool negated)
        {
            var comparison = Comparison(Next(), swapped);
            var name = swapped ? Next() : first;
            _failed |= comparison is null;
            if (swapped && Take("("))
            {
                return TextFunction(name, negated, first, comparison.GetValueOrDefault());
            }

            var slot = resolve(name);
            var literal = swapped ? first : Literal();
            var operation = comparison.GetValueOrDefault();
            return Leaf(slot, negated ? Opposite(operation) : operation, literal);
        }

        /// <summary>Reads both BETWEEN bounds and selects the appropriate interval or complement.</summary>
        /// <param name="slot">Compared column.</param>
        /// <param name="negated">Whether to select outside the interval.</param>
        /// <returns>The combined bounds predicate.</returns>
        private SqlVectorizedPredicate Between(int slot, bool negated)
        {
            var low = Literal();
            var conjunction = Take("AND");
            var high = Literal();
            _failed |= !conjunction;
            var lower = negated ? VectorComparison.Less : VectorComparison.GreaterOrEqual;
            var upper = negated ? VectorComparison.Greater : VectorComparison.LessOrEqual;
            return Combine(Leaf(slot, lower, low), Leaf(slot, upper, high), negated);
        }

        /// <summary>Binds the literal using the column's numeric domain.</summary>
        /// <param name="slot">Resolved slot.</param>
        /// <param name="comparison">Requested comparison.</param>
        /// <param name="literal">SQL literal text.</param>
        /// <returns>Comparison leaf.</returns>
        private SqlVectorizedPredicate Leaf(int slot, VectorComparison comparison, string literal)
        {
            _failed |= slot < 0;
            if (Pair(slot, comparison, literal, false) is { } pair)
            {
                return pair;
            }

            if (TemporalKind(slot) is { } temporal)
            {
                return new(slot, comparison, TemporalValue(temporal, literal));
            }

            if (BooleanLeaf(slot, comparison, literal) is { } booleanLeaf)
            {
                return booleanLeaf;
            }

            return slot >= 0 && textColumn?.Invoke(slot) == true
                ? TextLeaf(slot, comparison, literal)
                : NumericLeaf(slot, comparison, literal);
        }

        /// <summary>Binds a numeric literal in the destination column's domain.</summary>
        /// <param name="slot">Resolved column slot.</param>
        /// <param name="comparison">Requested comparison.</param>
        /// <param name="literal">SQL literal text.</param>
        /// <returns>Numeric comparison leaf.</returns>
        private SqlVectorizedPredicate NumericLeaf(int slot, VectorComparison comparison, string literal)
        {
            var isReal = slot >= 0 && real?.Invoke(slot) == true;
            if (isReal && Number(literal) is { } number)
            {
                return new(slot, comparison, number);
            }

            _failed |= !Integer(literal, out var constant) || isReal;
            return new(slot, comparison, constant);
        }

        /// <summary>Binds a binary SQL text comparison literal.</summary>
        /// <param name="slot">Text slot.</param>
        /// <param name="comparison">Requested comparison.</param>
        /// <param name="literal">Quoted SQL literal.</param>
        /// <returns>Text leaf or an unused failed leaf.</returns>
        private SqlVectorizedPredicate TextLeaf(int slot, VectorComparison comparison, string literal)
        {
            var quoted = literal.Length >= 2 && literal[0] == '\'' && literal[^1] == '\'';
            _failed |= !quoted;
            return new(slot, comparison, quoted ? SqlStringLiteral.Read(literal) : string.Empty);
        }

        /// <summary>Resolves the right identifier through the same verified selector map as the left.</summary>
        /// <param name="slot">Left column.</param>
        /// <param name="comparison">Normalized comparison.</param>
        /// <param name="operand">Candidate identifier.</param>
        /// <param name="identity">Compare nulls as values.</param>
        /// <returns>A pair comparison or null for literal binding.</returns>
        private SqlVectorizedPredicate? Pair(int slot, VectorComparison comparison, string operand, bool identity)
        {
            if (slot < 0 || !IsColumnCandidate(operand))
            {
                return null;
            }

            var other = resolve(operand);
            if (other < 0)
            {
                return null;
            }

            var text = textColumn?.Invoke(slot) == true;
            _failed |= text != (textColumn?.Invoke(other) == true);
            _failed |= boolean(slot) != boolean(other);
            _failed |= TemporalKind(slot) != TemporalKind(other);
            return new(new SqlPairSelection(slot, other, comparison, identity, text, real?.Invoke(slot) == true, real?.Invoke(other) == true));
        }

        /// <summary>Reads a numeric token or an explicit DOUBLE string cast.</summary>
        /// <returns>Numeric spelling, or an unsupported token.</returns>
        private string Literal()
        {
            var text = Next();
            if (TypedLiteral(text))
            {
                return $"@{text}{Next()}";
            }

            if (!text.Equals("CAST", StringComparison.OrdinalIgnoreCase))
            {
                return text;
            }

            var open = Take("(");
            var value = Next();
            var type = Take("AS") && Take("DOUBLE");
            var close = Take(")");
            _failed |= !open || !type || !close || value.Length < 2 || value[0] != '\'' || value[^1] != '\'';
            return _failed ? string.Empty : $"#{value[1..^1]}";
        }

        /// <summary>Consumes the next token.</summary>
        /// <returns>The token, or an empty string at the end.</returns>
        private string Next()
        {
            if (_position == _tokens.Count)
            {
                return string.Empty;
            }

            _position++;
            return _tokens[_position - 1];
        }

        /// <summary>Consumes a keyword or symbol when it is next.</summary>
        /// <param name="expected">Expected token.</param>
        /// <returns>Whether it was consumed.</returns>
        private bool Take(string expected)
        {
            if (_position == _tokens.Count || !_tokens[_position].Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            _position++;
            return true;
        }

        /// <summary>Reserves consecutive scratch selections.</summary>
        /// <param name="count">Selections to reserve.</param>
        /// <returns>First reserved index.</returns>
        private int Reserve(int count)
        {
            Buffers += count;
            return Buffers - count;
        }
    }
}
