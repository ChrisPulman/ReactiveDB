// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Parses bounded boolean search expressions.</summary>
internal sealed class FullTextQueryParser
{
    /// <summary>Maximum recursive expression depth.</summary>
    private const int MaximumDepth = 64;

    /// <summary>And precedence.</summary>
    private const int AndPrecedence = 2;

    /// <summary>Not precedence.</summary>
    private const int NotPrecedence = 3;

    /// <summary>Search _source.</summary>
    private readonly string _source;

    /// <summary>Cancellation for scanning and parsing.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>Whether adjacent expressions are joined with AND.</summary>
    private readonly bool _conjunctive;

    /// <summary>Current _source offset.</summary>
    private int _position;

    /// <summary>Current token _kind.</summary>
    private string _kind = string.Empty;

    /// <summary>Current literal _value.</summary>
    private string _value = string.Empty;

    /// <summary>Initializes a new instance of the <see cref="FullTextQueryParser"/> class.</summary>
    /// <param name="source">Source.</param>
    /// <param name="conjunctive">Whether adjacency implies AND.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    private FullTextQueryParser(string source, bool conjunctive, CancellationToken cancellationToken)
    {
        _source = source;
        _cancellationToken = cancellationToken;
        _conjunctive = conjunctive;
    }

    /// <summary>Parses a complete search query.</summary>
    /// <param name="query">Search expression.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <param name="conjunctive">Whether adjacency implies AND instead of OR.</param>
    /// <returns>Immutable syntax tree.</returns>
    /// <exception cref="FormatException">Invalid syntax.</exception>
    internal static FullTextQueryNode Parse(string query, CancellationToken cancellationToken, bool conjunctive = true)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parser = new FullTextQueryParser(query, conjunctive, cancellationToken);
        parser.Next();
        var result = parser.Expression(0, 0);
        if (parser._kind != "End")
        {
            throw new FormatException("Unexpected search token.");
        }

        return result;
    }

    /// <summary>Creates a node while bounding the resulting tree height.</summary>
    /// <param name="kind">Operator.</param>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>Bounded syntax node.</returns>
    /// <exception cref="FormatException">Tree height exceeds the limit.</exception>
    private static FullTextQueryNode CreateNode(string kind, FullTextQueryNode left, FullTextQueryNode? right)
    {
        var node = new FullTextQueryNode(kind, string.Empty, left, right);
        if (node.Height > MaximumDepth)
        {
            throw new FormatException("Search tree height limit exceeded.");
        }

        return node;
    }

    /// <summary>Parses an expression at a minimum precedence.</summary>
    /// <param name="minimum">Precedence.</param>
    /// <param name="depth">Depth.</param>
    /// <returns>Tree.</returns>
    /// <exception cref="FormatException">Nesting limit.</exception>
    private FullTextQueryNode Expression(int minimum, int depth)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (depth >= MaximumDepth)
        {
            throw new FormatException("Search nesting limit exceeded.");
        }

        var left = Primary(depth);

        while (true)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var operation = Connective();
            var precedence = operation == "OR" ? 1 : AndPrecedence;
            if (_kind is "End" or ")" || precedence < minimum)
            {
                return left;
            }

            if (_kind is "AND" or "OR")
            {
                Next();
            }

            left = CreateNode(operation, left, Expression(precedence + 1, depth + 1));
        }
    }

    /// <summary>Resolves implicit adjacency without changing explicit operator precedence.</summary>
    /// <returns>Boolean connective between operands.</returns>
    private string Connective()
    {
        if (_kind is "AND" or "OR")
        {
            return _kind;
        }

        return _conjunctive ? "AND" : "OR";
    }

    /// <summary>Reads an operand.</summary>
    /// <param name="depth">Depth.</param>
    /// <returns>Operand.</returns>
    /// <exception cref="FormatException">Invalid syntax.</exception>
    private FullTextQueryNode Primary(int depth)
    {
        FullTextQueryNode left;
        var token = _kind;
        var text = _value;
        Next();
        if (token == "NOT")
        {
            left = CreateNode("NOT", Expression(NotPrecedence, depth + 1), null);
        }
        else if (token == "(")
        {
            left = Expression(0, depth + 1);
            if (_kind != ")")
            {
                throw new FormatException("Missing closing search parenthesis.");
            }

            Next();
        }
        else if (token is "Literal" or "Phrase")
        {
            left = new(token, text, null, null);
        }
        else
        {
            throw new FormatException("Expected a search literal.");
        }

        return left;
    }

    /// <summary>Reads the next token without interpreting SQL.</summary>
    private void Next()
    {
        _cancellationToken.ThrowIfCancellationRequested();
        while (_position < _source.Length && char.IsWhiteSpace(_source[_position]))
        {
            _cancellationToken.ThrowIfCancellationRequested();
            _position++;
        }

        _value = string.Empty;
        if (_position == _source.Length)
        {
            _kind = "End";
            return;
        }

        var character = _source[_position];
        _position++;
        if (character is '(' or ')')
        {
            _kind = character.ToString();
            return;
        }

        ReadLiteral(character);
    }

    /// <summary>Reads literal text.</summary>
    /// <param name="character">First character.</param>
    /// <exception cref="FormatException">Invalid phrase.</exception>
    private void ReadLiteral(char character)
    {
        var start = _position - 1;
        if (character == '"')
        {
            ReadPhrase();
            return;
        }

        while (_position < _source.Length && !char.IsWhiteSpace(_source[_position]) && _source[_position] is not '(' and not ')' and not '"')
        {
            _cancellationToken.ThrowIfCancellationRequested();
            _position++;
        }

        _value = _source[start.._position];
        _kind = _value is "AND" or "OR" or "NOT" ? _value : "Literal";
    }

    /// <summary>Reads quoted phrase contents.</summary>
    /// <exception cref="FormatException">Invalid phrase.</exception>
    private void ReadPhrase()
    {
        var start = _position;
        while (_position < _source.Length && _source[_position] != '"')
        {
            _cancellationToken.ThrowIfCancellationRequested();
            _position++;
        }

        if (_position == _source.Length || _position == start)
        {
            throw new FormatException("Unterminated or empty search phrase.");
        }

        _value = _source[start.._position];
        _position++;
        _kind = "Phrase";
    }
}
