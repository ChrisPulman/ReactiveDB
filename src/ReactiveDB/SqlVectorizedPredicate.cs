// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Integer column-versus-constant comparisons joined by conjunctions and disjunctions, evaluated as batch selections.</summary>
/// <remarks>Selections stay in ascending physical order without repeats, so a disjunction merges two selections.</remarks>
internal sealed class SqlVectorizedPredicate
{
    /// <summary>Left operand of a conjunction or disjunction.</summary>
    private readonly SqlVectorizedPredicate? _left;

    /// <summary>Right operand of a conjunction or disjunction.</summary>
    private readonly SqlVectorizedPredicate? _right;

    /// <summary>Whether this node is a disjunction.</summary>
    private readonly bool _any;

    /// <summary>First scratch selection of a conjunction or disjunction.</summary>
    private readonly int _buffer;

    /// <summary>Compared integer slot of a leaf.</summary>
    private readonly int _slot;

    /// <summary>Comparison of a leaf.</summary>
    private readonly VectorComparison _comparison;

    /// <summary>Right operand of a leaf.</summary>
    private readonly long _constant;

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class as a comparison.</summary>
    /// <param name="slot">Integer slot.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="constant">Constant operand.</param>
    private SqlVectorizedPredicate(int slot, VectorComparison comparison, long constant) => (_slot, _comparison, _constant) = (slot, comparison, constant);

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class as a conjunction or disjunction.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="any">Whether this is a disjunction.</param>
    /// <param name="buffer">First scratch selection.</param>
    private SqlVectorizedPredicate(SqlVectorizedPredicate left, SqlVectorizedPredicate right, bool any, int buffer) => (_left, _right, _any, _buffer) = (left, right, any, buffer);

    /// <summary>Parses a WHERE clause of integer comparisons with constants, BETWEEN, conjunctions, disjunctions and parentheses.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="resolve">Returns the integer slot of a column name, or a negative value.</param>
    /// <param name="buffers">Number of scratch selections the predicate needs.</param>
    /// <returns>The predicate, or null when any part is unsupported.</returns>
    internal static SqlVectorizedPredicate? Parse(string text, Func<string, int> resolve, out int buffers)
    {
        var parser = new Parser(Tokenize(text), resolve);
        var result = parser.Any();
        buffers = parser.Buffers;
        return parser.Complete ? result : null;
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
            return VectorOperators.Filter<long, Int64VectorKernel>(new(scan.Integers(_slot), input), _comparison, _constant, mode, destination, token);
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
        if (char.IsAsciiLetter(symbol) || symbol == '_')
        {
            return Skip(text, next, static c => char.IsAsciiLetterOrDigit(c) || c == '_');
        }

        return char.IsAsciiDigit(symbol) || (symbol == '-' && Next(text, next, char.IsAsciiDigit))
            ? Skip(text, next, char.IsAsciiDigit)
            : SymbolEnd(text, symbol, start);
    }

    /// <summary>Finds the end of a comparison symbol or parenthesis.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="symbol">First character.</param>
    /// <param name="start">Index of <paramref name="symbol"/>.</param>
    /// <returns>Index after the token, or <paramref name="start"/> for an unsupported character.</returns>
    private static int SymbolEnd(string text, char symbol, int start)
    {
        var next = start + 1;
        if (symbol is '<' or '>' or '!')
        {
            return Next(text, next, static c => c is '=' or '>') ? next + 1 : next;
        }

        return symbol is '(' or ')' or '=' ? next : start;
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

    /// <summary>Recursive descent over predicate tokens that records the first failure instead of throwing.</summary>
    /// <param name="tokens">Predicate tokens, or null when tokenizing failed.</param>
    /// <param name="resolve">Integer slot lookup.</param>
    private sealed class Parser(List<string>? tokens, Func<string, int> resolve)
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
        /// <returns>Predicate.</returns>
        internal SqlVectorizedPredicate Any()
        {
            var left = All();
            while (Take("OR"))
            {
                left = new(left, All(), true, Reserve(DisjunctionBuffers));
            }

            return left;
        }

        /// <summary>Reads an integer constant token.</summary>
        /// <param name="token">Identifier, integer or symbol token.</param>
        /// <param name="value">Parsed value.</param>
        /// <returns>Whether the token is an integer in the 64-bit range.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static bool Integer(string token, out long value) => long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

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

        /// <summary>Parses conjunctions.</summary>
        /// <returns>Predicate.</returns>
        private SqlVectorizedPredicate All()
        {
            var left = Unit();
            while (Take("AND"))
            {
                left = new(left, Unit(), false, Reserve(1));
            }

            return left;
        }

        /// <summary>Parses a parenthesized predicate or one comparison.</summary>
        /// <returns>Predicate.</returns>
        private SqlVectorizedPredicate Unit()
        {
            if (!Take("("))
            {
                return Compare();
            }

            _depth++;
            _failed |= _depth > MaximumDepth;
            var inner = _failed ? Compare() : Any();
            _depth--;
            _failed |= !Take(")");
            return inner;
        }

        /// <summary>Parses a column compared with an integer in either order, or a column BETWEEN two integers.</summary>
        /// <returns>Predicate.</returns>
        private SqlVectorizedPredicate Compare()
        {
            var first = Next();
            var swapped = Integer(first, out var constant);
            if (!swapped && Take("BETWEEN"))
            {
                var column = resolve(first);
                var lower = Integer(Next(), out var low);
                var conjunction = Take("AND");
                var upper = Integer(Next(), out var high);
                _failed |= column < 0 || !lower || !conjunction || !upper;
                return new(new(column, VectorComparison.GreaterOrEqual, low), new(column, VectorComparison.LessOrEqual, high), false, Reserve(1));
            }

            var comparison = Comparison(Next(), swapped);
            var slot = resolve(swapped ? Next() : first);
            var literal = swapped || Integer(Next(), out constant);
            _failed |= comparison is null || slot < 0 || !literal;
            return new(slot, comparison.GetValueOrDefault(), constant);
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
