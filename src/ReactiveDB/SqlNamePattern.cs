// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounded, reflection-free column-name pattern matching.</summary>
internal sealed class SqlNamePattern
{
    /// <summary>Radix for decimal repetition counts.</summary>
    private const int DecimalBase = 10;

    /// <summary>Maximum accepted pattern length.</summary>
    private const int MaximumPatternLength = 512;

    /// <summary>Maximum accepted column-name length.</summary>
    private const int MaximumNameLength = 4096;

    /// <summary>Maximum node evaluations across all search positions.</summary>
    private const int MaximumOperations = 100_000;

    /// <summary>Mask that selects the node evaluations that check for cancellation.</summary>
    private const int CancellationMask = 1023;

    /// <summary>Maximum nested capture depth.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Operators that require the expression parser after stripping anchors.</summary>
    private static readonly System.Buffers.SearchValues<char> Operators = System.Buffers.SearchValues.Create(@"^$()[]\.*+?{}|");

    /// <summary>Source expression.</summary>
    private readonly string _pattern;

    /// <summary>Whether dots consume newlines.</summary>
    private readonly bool _dotNewline;

    /// <summary>Whether the expression must consume the entire name.</summary>
    private readonly bool _whole;

    /// <summary>Whether wildcard syntax is enabled.</summary>
    private readonly bool _glob;

    /// <summary>Parsed expression tree.</summary>
    private readonly Node? _root;

    /// <summary>Literal comparison mode.</summary>
    private readonly StringComparison _comparison;

    /// <summary>Current parser position.</summary>
    private int _offset;

    /// <summary>Number of capturing groups.</summary>
    private int _groups;

    /// <summary>Initializes a new instance of the <see cref="SqlNamePattern"/> class.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="whole">Require a whole-name match.</param>
    /// <param name="glob">Use wildcard syntax.</param>
    /// <param name="ignoreCase">Match invariant case equivalents.</param>
    /// <param name="dotNewline">Allow wildcard dots to match newlines.</param>
    internal SqlNamePattern(string pattern, bool whole, bool glob, bool ignoreCase = false, bool dotNewline = false)
    {
        if (pattern.Length > MaximumPatternLength)
        {
            throw InvalidPattern();
        }

        _comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        _pattern = pattern;
        _dotNewline = dotNewline;
        _whole = whole;
        _glob = glob;
        if (!whole && !LiteralText().ContainsAny(Operators))
        {
            return;
        }

        _root = glob ? ParseGlob() : ParseAlternatives(0);
        Configure(_root, ignoreCase, dotNewline);
        if (_offset != pattern.Length)
        {
            throw InvalidPattern();
        }
    }

    /// <summary>Expression node operation.</summary>
    private enum Kind
    {
        /// <summary>Sequence operation.</summary>
        Sequence = 0,
        /// <summary>Alternative operation.</summary>
        Alternative = 1,
        /// <summary>Group operation.</summary>
        Group = 2,
        /// <summary>Repeat operation.</summary>
        Repeat = 3,
        /// <summary>Start operation.</summary>
        Start = 4,
        /// <summary>End operation.</summary>
        End = 5,
        /// <summary>Any operation.</summary>
        Any = 6,
        /// <summary>Character operation.</summary>
        Character = 7,
    }

    /// <summary>Gets the parsed number of capture groups.</summary>
    internal int GroupCount => _groups;

    /// <summary>Tests a whole expression without allocating capture strings.</summary>
    /// <param name="name">Input text.</param>
    /// <returns>Whether the expression consumes the entire input.</returns>
    /// <exception cref="FormatException">The input exceeds the matching limit.</exception>
    internal bool MatchesWhole(string name)
    {
        if (name.Length > MaximumNameLength)
        {
            throw InvalidPattern();
        }

        var remaining = MaximumOperations;
        foreach (var state in Evaluate(_root!, new(0, []), name, ref remaining))
        {
            if (state.Position == name.Length)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Matches a column name and returns its captures.</summary>
    /// <param name="name">Input column label.</param>
    /// <returns>The name and numbered captures, or null for no match.</returns>
    internal string[]? Match(string name)
    {
        if (name.Length > MaximumNameLength)
        {
            throw InvalidPattern();
        }

        if (_root is null)
        {
            return MatchesLiteral(name) ? [name] : null;
        }

        return MatchExpression(_root, name);
    }

    /// <summary>Finds the next match with absolute input bounds.</summary>
    /// <param name="name">Input text.</param>
    /// <param name="offset">First search position.</param>
    /// <returns>Bounds and captures, or null.</returns>
    /// <exception cref="FormatException">Input exceeds the supported bound.</exception>
    internal (int Start, int End, string[] Captures)? Find(string name, int offset)
    {
        if (name.Length > MaximumNameLength)
        {
            throw InvalidPattern();
        }

        // Callers search a text repeatedly, and each search can be shorter than the periodic check.
        SqlQueryScope.Check();
        var root = _root;
        if (root is null)
        {
            var literal = LiteralText();
            var index = FindLiteral(name, offset, literal);
            return index < 0 ? null : (index, index + literal.Length, [name.Substring(index, literal.Length)]);
        }

        var remaining = MaximumOperations;
        for (var start = offset; start <= name.Length; start = SqlCharacter.Next(name, start))
        {
            var initial = new State(start, new string[_groups + 1]);
            var matches = Evaluate(root, initial, name, ref remaining);
            if (matches.Count == 0)
            {
                continue;
            }

            var state = matches[0];
            var captures = state.Captures;
            captures[0] = name[start..state.Position];
            return (start, state.Position, captures);
        }

        return null;
    }

    /// <summary>Checks the pattern and case option for a repeated match.</summary>
    /// <param name="pattern">Pattern text.</param>
    /// <param name="ignoreCase">Ignore character case.</param>
    /// <param name="dotNewline">Allow dots to consume newlines.</param>
    /// <returns>Whether this parsed expression can be reused.</returns>
    internal bool MatchesPattern(string pattern, bool ignoreCase, bool dotNewline = false) =>
        _pattern == pattern && _dotNewline == dotNewline && _comparison == (ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>Creates a deterministic pattern validation error.</summary>
    /// <returns>A validation exception.</returns>
    private static FormatException InvalidPattern() => new("Invalid or excessively complex column-name pattern.");

    /// <summary>Consumes one operation from the evaluation budget.</summary>
    /// <param name="remaining">Remaining evaluation budget.</param>
    private static void Spend(ref int remaining)
    {
        remaining--;
        if (remaining < 0)
        {
            throw InvalidPattern();
        }

        if ((remaining & CancellationMask) == 0)
        {
            SqlQueryScope.Check();
        }
    }

    /// <summary>Evaluates one expression node.</summary>
    /// <param name="node">Expression being evaluated.</param>
    /// <param name="state">Current position and captures.</param>
    /// <param name="name">Input column label.</param>
    /// <param name="remaining">Remaining evaluation budget.</param>
    /// <returns>Reachable positions and captures.</returns>
    private static List<State> Evaluate(Node node, State state, string name, ref int remaining)
    {
        Spend(ref remaining);
        return node.Kind switch
        {
            Kind.Sequence => EvaluateSequence(node, state, name, ref remaining),
            Kind.Alternative => EvaluateAlternatives(node, state, name, ref remaining),
            Kind.Group => EvaluateGroup(node, state, name, ref remaining),
            Kind.Repeat => EvaluateRepeat(node, state, name, ref remaining),
            Kind.Start => state.Position == 0 ? new() { state } : new(),
            Kind.End => state.Position == name.Length ? new() { state } : new(),
            _ => EvaluateCharacter(node, state, name),
        };
    }

    /// <summary>Consumes a matching character.</summary>
    /// <param name="node">Expression being evaluated.</param>
    /// <param name="state">Current position and captures.</param>
    /// <param name="name">Input column label.</param>
    /// <returns>The advanced state on success, otherwise an empty list.</returns>
    private static List<State> EvaluateCharacter(Node node, State state, string name)
    {
        if (state.Position >= name.Length)
        {
            return new();
        }

        var value = SqlCharacter.Read(name, state.Position);
        return Accepts(node, value) ? new() { new(state.Position + SqlCharacter.Width(value), state.Captures) } : new();
    }

    /// <summary>Combines child expressions in order, keeping the first capture path at each position.</summary>
    /// <param name="node">Expression being evaluated.</param>
    /// <param name="state">Current position and captures.</param>
    /// <param name="name">Input column label.</param>
    /// <param name="remaining">Remaining evaluation budget.</param>
    /// <returns>States that consumed the entire sequence.</returns>
    private static List<State> EvaluateSequence(Node node, State state, string name, ref int remaining)
    {
        List<State> result = new() { state };
        foreach (var child in node.Children)
        {
            var next = new List<State>();
            var positions = new HashSet<int>();
            foreach (var item in result)
            {
                foreach (var match in Evaluate(child, item, name, ref remaining))
                {
                    if (positions.Add(match.Position))
                    {
                        next.Add(match);
                    }
                }
            }

            result = next;
        }

        return result;
    }

    /// <summary>Evaluates alternatives in declaration order.</summary>
    /// <param name="node">Expression being evaluated.</param>
    /// <param name="state">Current position and captures.</param>
    /// <param name="name">Input column label.</param>
    /// <param name="remaining">Remaining evaluation budget.</param>
    /// <returns>States reachable through any branch.</returns>
    private static List<State> EvaluateAlternatives(Node node, State state, string name, ref int remaining)
    {
        var result = new List<State>();
        foreach (var child in node.Children)
        {
            result.AddRange(Evaluate(child, state, name, ref remaining));
        }

        return result;
    }

    /// <summary>Records the substring consumed by a capture group.</summary>
    /// <param name="node">Expression being evaluated.</param>
    /// <param name="state">Current position and captures.</param>
    /// <param name="name">Input column label.</param>
    /// <param name="remaining">Remaining evaluation budget.</param>
    /// <returns>States with this group's capture recorded.</returns>
    private static List<State> EvaluateGroup(Node node, State state, string name, ref int remaining)
    {
        if (state.Captures.Length == 0)
        {
            return Evaluate(node.Children[0], state, name, ref remaining);
        }

        var result = new List<State>();
        foreach (var match in Evaluate(node.Children[0], state, name, ref remaining))
        {
            var captures = (string[])match.Captures.Clone();
            captures[node.Group] = name[state.Position..match.Position];
            result.Add(new(match.Position, captures));
        }

        return result;
    }

    /// <summary>Evaluates repetition counts in greedy order.</summary>
    /// <param name="node">Expression being evaluated.</param>
    /// <param name="state">Current position and captures.</param>
    /// <param name="name">Input column label.</param>
    /// <param name="remaining">Remaining evaluation budget.</param>
    /// <returns>Matches ordered by decreasing repetition count.</returns>
    private static List<State> EvaluateRepeat(Node node, State state, string name, ref int remaining)
    {
        var layers = new List<List<State>> { new() { state } };
        var maximum = Math.Min(node.Maximum, name.Length + node.Minimum + 1);
        for (var count = 1; count <= maximum; count++)
        {
            var layer = EvaluateLayer(node, layers[^1], count, name, ref remaining);
            if (layer.Count == 0)
            {
                break;
            }

            layers.Add(layer);
        }

        var result = new List<State>();
        for (var count = layers.Count - 1; count >= node.Minimum; count--)
        {
            result.AddRange(layers[count]);
        }

        return result;
    }

    /// <summary>Builds one repetition layer while discarding duplicate positions.</summary>
    /// <param name="node">Expression being evaluated.</param>
    /// <param name="previous">The previous.</param>
    /// <param name="count">The count.</param>
    /// <param name="name">Input column label.</param>
    /// <param name="remaining">Remaining evaluation budget.</param>
    /// <returns>Distinct states after another repetition.</returns>
    private static List<State> EvaluateLayer(Node node, List<State> previous, int count, string name, ref int remaining)
    {
        var layer = new List<State>();
        var seen = new HashSet<int>();
        foreach (var item in previous)
        {
            foreach (var match in Evaluate(node.Children[0], item, name, ref remaining))
            {
                if ((match.Position != item.Position || count <= node.Minimum) && seen.Add(match.Position))
                {
                    layer.Add(match);
                }
            }
        }

        return layer;
    }

    /// <summary>Checks a character against a literal, wildcard, or character class.</summary>
    /// <param name="node">Expression being evaluated.</param>
    /// <param name="value">The value.</param>
    /// <returns>Whether the character satisfies the node.</returns>
    private static bool Accepts(Node node, int value)
    {
        if (node.Kind == Kind.Any)
        {
            return node.DotNewline || value != '\n';
        }

        var found = false;
        foreach (var range in node.Ranges)
        {
            found |= Range(value, range, node.IgnoreCase);
        }

        foreach (var category in node.Categories)
        {
            var matches = char.ToLowerInvariant(category) switch
            {
                'd' => SqlCharacter.IsDigit(value),
                'w' => SqlCharacter.IsWord(value),
                _ => SqlCharacter.IsSpace(value),
            };
            found |= matches != char.IsUpper(category);
        }

        return found != node.Negate;
    }

    /// <summary>Checks a character range with optional invariant folding.</summary>
    /// <param name="value">Input character.</param>
    /// <param name="range">Inclusive range.</param>
    /// <param name="ignoreCase">Apply folding.</param>
    /// <returns>Whether accepted.</returns>
    private static bool Range(int value, (int First, int Last) range, bool ignoreCase)
    {
        if (value >= range.First && value <= range.Last)
        {
            return true;
        }

        var upper = SqlCharacter.Upper(value);
        var lower = SqlCharacter.Lower(value);
        return ignoreCase && ((upper >= range.First && upper <= range.Last) || (lower >= range.First && lower <= range.Last));
    }

    /// <summary>Configures matching flags across the parsed tree.</summary>
    /// <param name="node">Node.</param>
    /// <param name="ignoreCase">Case mode.</param>
    /// <param name="dotNewline">Allow dots to consume newlines.</param>
    private static void Configure(Node node, bool ignoreCase, bool dotNewline)
    {
        node.IgnoreCase = ignoreCase;
        node.DotNewline = dotNewline;
        foreach (var child in node.Children)
        {
            Configure(child, ignoreCase, dotNewline);
        }
    }

    /// <summary>Creates a literal character node.</summary>
    /// <param name="value">The value.</param>
    /// <returns>A node matching exactly this character.</returns>
    private static Node Literal(int value)
    {
        var node = new Node(Kind.Character);
        node.Ranges.Add((value, value));
        return node;
    }

    /// <summary>Creates a bounded repetition node.</summary>
    /// <param name="child">The child.</param>
    /// <param name="minimum">The minimum.</param>
    /// <param name="maximum">The maximum.</param>
    /// <returns>A node with the specified repetition bounds.</returns>
    private static Node Repeat(Node child, int minimum, int maximum)
    {
        var node = new Node(Kind.Repeat) { Minimum = minimum, Maximum = maximum };
        node.Children.Add(child);
        return node;
    }

    /// <summary>Checks the supported regular-expression escapes.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether the escape is supported.</returns>
    private static bool IsValidEscape(char value) => !char.IsLetterOrDigit(value) || "dDwWsStrn".Contains(value, StringComparison.Ordinal);

    /// <summary>Strips at most one anchor at each end.</summary>
    /// <returns>Pattern body without edge anchors.</returns>
    private ReadOnlySpan<char> LiteralText()
    {
        var text = _pattern.AsSpan();
        text = text.StartsWith('^') ? text[1..] : text;
        return text.EndsWith('$') ? text[..^1] : text;
    }

    /// <summary>Locates a literal relative to the original input anchors.</summary>
    /// <param name="name">Input text.</param>
    /// <param name="offset">First permitted match position.</param>
    /// <param name="literal">Unanchored text.</param>
    /// <returns>Absolute match position or minus one.</returns>
    private int FindLiteral(string name, int offset, ReadOnlySpan<char> literal)
    {
        if (_pattern.StartsWith('^'))
        {
            return offset == 0 && MatchesLiteral(name) ? 0 : -1;
        }

        if (_pattern.EndsWith('$'))
        {
            return name.AsSpan(offset).EndsWith(literal, _comparison) ? name.Length - literal.Length : -1;
        }

        return name.IndexOf(_pattern, offset, _comparison);
    }

    /// <summary>Compares a literal directly without allocating matcher states.</summary>
    /// <param name="name">Input column label.</param>
    /// <returns>Whether the label satisfies both anchors.</returns>
    private bool MatchesLiteral(ReadOnlySpan<char> name)
    {
        var literal = LiteralText();
        if (_pattern.StartsWith('^'))
        {
            return _pattern.EndsWith('$') ? name.Equals(literal, _comparison) : name.StartsWith(literal, _comparison);
        }

        return _pattern.EndsWith('$') ? name.EndsWith(literal, _comparison) : name.Contains(literal, _comparison);
    }

    /// <summary>Searches possible starting positions in order.</summary>
    /// <param name="root">Parsed expression.</param>
    /// <param name="name">Input column label.</param>
    /// <returns>Captures for the first successful path, or null.</returns>
    private string[]? MatchExpression(Node root, string name)
    {
        var remaining = MaximumOperations;
        for (var start = 0; start <= (_whole ? 0 : name.Length); start = SqlCharacter.Next(name, start))
        {
            var initial = new State(start, new string[_groups + 1]);
            foreach (var state in Evaluate(root, initial, name, ref remaining))
            {
                if (_whole && state.Position != name.Length)
                {
                    continue;
                }

                var captures = state.Captures;
                for (var group = 1; group < captures.Length; group++)
                {
                    captures[group] ??= string.Empty;
                }

                captures[0] = name;
                return captures;
            }
        }

        return null;
    }

    /// <summary>Parses wildcard syntax.</summary>
    /// <returns>A sequence of wildcard and literal nodes.</returns>
    private Node ParseGlob()
    {
        var sequence = new Node(Kind.Sequence);
        while (_offset < _pattern.Length)
        {
            var value = ReadCharacter();
            if (value == '\\')
            {
                sequence.Children.Add(Literal(ReadEscaped()));
                continue;
            }

            sequence.Children.Add(value switch
            {
                '*' => Repeat(new(Kind.Any), 0, int.MaxValue),
                '?' => new Node(Kind.Any),
                '[' => ParseClass(),
                _ => Literal(value),
            });
        }

        return sequence;
    }

    /// <summary>Parses alternatives containing ordered expression sequences.</summary>
    /// <param name="depth">Current group nesting depth.</param>
    /// <returns>The parsed branches.</returns>
    private Node ParseAlternatives(int depth)
    {
        if (depth > MaximumDepth)
        {
            throw InvalidPattern();
        }

        var alternatives = new Node(Kind.Alternative);
        do
        {
            var sequence = new Node(Kind.Sequence);
            while (_offset < _pattern.Length && _pattern[_offset] is not ')' and not '|')
            {
                var atom = ParseAtom(depth);
                if (_offset < _pattern.Length)
                {
                    atom = ParseQuantifier(atom);
                }

                sequence.Children.Add(atom);
            }

            alternatives.Children.Add(sequence);
            if (_offset >= _pattern.Length || _pattern[_offset] != '|')
            {
                break;
            }

            _offset++;
        }
        while (true);

        return alternatives.Children.Count == 1 ? alternatives.Children[0] : alternatives;
    }

    /// <summary>Parses one regular-expression atom.</summary>
    /// <param name="depth">Current group nesting depth.</param>
    /// <returns>A single expression node.</returns>
    private Node ParseAtom(int depth)
    {
        var value = ReadCharacter();
        return value switch
        {
            '(' => ParseGroup(depth),
            '[' => ParseClass(),
            '.' => new(Kind.Any),
            '^' => new(Kind.Start),
            '$' => new(Kind.End),
            '\\' => ParseEscaped(),
            '*' or '+' or '?' or '{' or '}' => throw InvalidPattern(),
            _ => Literal(value),
        };
    }

    /// <summary>Parses and numbers a capturing group.</summary>
    /// <param name="depth">Current group nesting depth.</param>
    /// <returns>A numbered group node.</returns>
    private Node ParseGroup(int depth)
    {
        _groups++;
        var group = _groups;
        var contents = ParseAlternatives(depth + 1);
        Require(')');
        var node = new Node(Kind.Group) { Group = group };
        node.Children.Add(contents);
        return node;
    }

    /// <summary>Parses a literal or character-category escape.</summary>
    /// <returns>The escaped literal or character category.</returns>
    private Node ParseEscaped()
    {
        var start = _offset;
        var escaped = ReadEscaped();
        if ("dDwWsS".Contains(_pattern[start], StringComparison.Ordinal))
        {
            var category = new Node(Kind.Character);
            category.Categories.Add(_pattern[start]);
            return category;
        }

        return Literal(escaped);
    }

    /// <summary>Parses an optional repetition suffix.</summary>
    /// <param name="atom">The atom.</param>
    /// <returns>The original atom or its repetition node.</returns>
    private Node ParseQuantifier(Node atom)
    {
        switch (_pattern[_offset])
        {
            case '*':
            {
                _offset++;
                return Repeat(atom, 0, int.MaxValue);
            }

            case '+':
            {
                _offset++;
                return Repeat(atom, 1, int.MaxValue);
            }

            case '?':
            {
                _offset++;
                return Repeat(atom, 0, 1);
            }

            case '{':
            {
                _offset++;
                var minimum = ReadNumber();
                var maximum = minimum;
                if (_offset < _pattern.Length && _pattern[_offset] == ',')
                {
                    _offset++;
                    maximum = _offset < _pattern.Length && _pattern[_offset] == '}' ? int.MaxValue : ReadNumber();
                }

                Require('}');
                if (maximum < minimum)
                {
                    throw InvalidPattern();
                }

                return Repeat(atom, minimum, maximum);
            }

            default:
            {
                return atom;
            }
        }
    }

    /// <summary>Parses a bracketed character class.</summary>
    /// <returns>A character class node.</returns>
    private Node ParseClass()
    {
        var node = new Node(Kind.Character);
        if (_offset < _pattern.Length && IsClassNegation(_pattern[_offset]))
        {
            node.Negate = true;
            _offset++;
        }

        var count = 0;
        while (_offset < _pattern.Length && _pattern[_offset] != ']')
        {
            count++;
            ParseClassItem(node);
        }

        Require(']');
        if (count == 0)
        {
            throw InvalidPattern();
        }

        return node;
    }

    /// <summary>Checks the character-class negation prefix.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether the prefix inverts membership.</returns>
    private bool IsClassNegation(char value) => value == '^' || (_glob && value == '!');

    /// <summary>Parses one category or range within a character class.</summary>
    /// <param name="node">Expression being evaluated.</param>
    private void ParseClassItem(Node node)
    {
        var first = ReadCharacter();
        if (first == '\\')
        {
            var start = _offset;
            first = ReadEscaped();
            if (!_glob && "dDwWsS".Contains(_pattern[start], StringComparison.Ordinal))
            {
                node.Categories.Add(_pattern[start]);
                return;
            }
        }

        var last = ReadRangeEnd(first);
        node.Ranges.Add((first, last));
    }

    /// <summary>Reads and validates an optional character range end.</summary>
    /// <param name="first">The first.</param>
    /// <returns>The inclusive upper bound.</returns>
    private int ReadRangeEnd(int first)
    {
        if (_offset + 1 >= _pattern.Length || _pattern[_offset] != '-' || _pattern[_offset + 1] == ']')
        {
            return first;
        }

        _offset++;
        var last = ReadCharacter();
        if (last == '\\')
        {
            last = ReadEscaped();
        }

        if (last < first)
        {
            throw InvalidPattern();
        }

        return last;
    }

    /// <summary>Consumes one source character.</summary>
    /// <returns>The next source character.</returns>
    private int ReadCharacter()
    {
        var value = SqlCharacter.Read(_pattern, _offset);
        _offset += SqlCharacter.Width(value);
        return value;
    }

    /// <summary>Consumes and validates an escaped character.</summary>
    /// <returns>The decoded character.</returns>
    private int ReadEscaped()
    {
        if (_offset >= _pattern.Length)
        {
            throw InvalidPattern();
        }

        var start = _offset;
        var value = ReadCharacter();
        if (!_glob && value == 'x')
        {
            const int digits = 2;
            if (_pattern.Length - _offset < digits || !byte.TryParse(_pattern.AsSpan(_offset, digits), System.Globalization.NumberStyles.AllowHexSpecifier, null, out var code))
            {
                throw InvalidPattern();
            }

            _offset += digits;
            return code;
        }

        if (!_glob && !IsValidEscape(_pattern[start]))
        {
            throw InvalidPattern();
        }

        return value switch { 't' => '\t', 'r' => '\r', 'n' => '\n', _ => value };
    }

    /// <summary>Consumes a bounded decimal repetition count.</summary>
    /// <returns>The repetition count.</returns>
    private int ReadNumber()
    {
        var start = _offset;
        var result = 0;
        while (_offset < _pattern.Length && char.IsAsciiDigit(_pattern[_offset]))
        {
            result = (result * DecimalBase) + ReadCharacter() - '0';
            if (result > MaximumNameLength)
            {
                throw InvalidPattern();
            }
        }

        if (start == _offset)
        {
            throw InvalidPattern();
        }

        return result;
    }

    /// <summary>Consumes a required delimiter.</summary>
    /// <param name="value">The value.</param>
    private void Require(char value)
    {
        if (_offset >= _pattern.Length || ReadCharacter() != value)
        {
            throw InvalidPattern();
        }
    }

    /// <summary>State used by the bounded matcher.</summary>
    /// <param name="Position">Next input position.</param>
    /// <param name="Captures">Numbered captures.</param>
    private readonly record struct State(int Position, string[] Captures);

    /// <summary>Node used by the bounded matcher.</summary>
    /// <param name="kind">The kind.</param>
    private sealed class Node(Kind kind)
    {
        /// <summary>Gets the operation to evaluate.</summary>
        internal Kind Kind { get; } = kind;

        /// <summary>Gets or sets case folding.</summary>
        internal bool IgnoreCase { get; set; }

        /// <summary>Gets or sets whether dots consume newlines.</summary>
        internal bool DotNewline { get; set; }

        /// <summary>Gets the ordered operands.</summary>
        internal List<Node> Children { get; } = new();

        /// <summary>Gets the inclusive character ranges.</summary>
        internal List<(int First, int Last)> Ranges { get; } = new();

        /// <summary>Gets the escaped character categories.</summary>
        internal List<char> Categories { get; } = new();

        /// <summary>Gets the lower repetition bound.</summary>
        internal int Minimum { get; init; }

        /// <summary>Gets the upper repetition bound.</summary>
        internal int Maximum { get; init; }

        /// <summary>Gets the capture index.</summary>
        internal int Group { get; init; }

        /// <summary>Gets or sets whether the character class is negated.</summary>
        internal bool Negate { get; set; }
    }
}
