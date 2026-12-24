// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;

namespace ReactiveDB;

/// <summary>Compiles a bounded subset of SQLite generated expressions.</summary>
internal static class SqliteGeneratedExpression
{
    /// <summary>Binds column references and supported generated expression operations.</summary>
    /// <param name="sql">Expression text.</param>
    /// <param name="resolve">Column accessor resolver.</param>
    /// <param name="functions">Application function bindings.</param>
    /// <returns>The compiled row evaluator.</returns>
    /// <exception cref="NotSupportedException">The expression is unsupported or exceeds the bounds.</exception>
    internal static Func<SqliteLogicalRow, object?> Bind(string sql, Func<string, Func<SqliteLogicalRow, object?>> resolve, SqliteFunctionScope functions = default)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(resolve);
        const int maximumCharacters = 16_384;
        if (sql.Length > maximumCharacters)
        {
            throw new NotSupportedException("Generated expression text limit exceeded.");
        }

        try
        {
            return new Parser(SqliteDdlTokens.Tokenize(sql), resolve, functions).Parse();
        }
        catch (InvalidDataException exception)
        {
            throw new NotSupportedException("Malformed generated expression.", exception);
        }
    }

    /// <summary>Consumes one expression and leaves index modifiers to the enclosing parser.</summary>
    /// <param name="tokens">Declaration tokens.</param>
    /// <param name="position">Start of the expression, advanced past the bound term.</param>
    /// <param name="resolve">Column resolver.</param>
    /// <param name="functions">Application function bindings.</param>
    /// <returns>Compiled expression reader.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Func<SqliteLogicalRow, object?> BindTerm(string[] tokens, ref int position, Func<string, Func<SqliteLogicalRow, object?>> resolve, SqliteFunctionScope functions = default) =>
        new Parser(tokens, resolve, functions).Term(ref position);

    /// <summary>Owns one bounded recursive descent parse.</summary>
    /// <param name="tokens">Raw SQL tokens.</param>
    /// <param name="resolve">Column resolver.</param>
    /// <param name="functions">Application function bindings.</param>
    private sealed class Parser(string[] tokens, Func<string, Func<SqliteLogicalRow, object?>> resolve, SqliteFunctionScope functions)
    {
        /// <summary>Maximum parsed nodes, including long operator chains.</summary>
        private const int MaximumNodes = SqliteFunctionScope.MaximumNodes;

        /// <summary>Multiplication, division and remainder precedence.</summary>
        private const int ProductPrecedence = 2;

        /// <summary>Concatenation precedence.</summary>
        private const int ConcatPrecedence = 3;

        /// <summary>Current token position.</summary>
        private int _position;

        /// <summary>Number of parsed nodes.</summary>
        private int _nodes;

        /// <summary>Parses an entire expression.</summary>
        /// <returns>The row evaluator.</returns>
        internal Func<SqliteLogicalRow, object?> Parse()
        {
            var result = Expression(0);
            if (_position != tokens.Length)
            {
                throw Unsupported();
            }

            return result;
        }

        /// <summary>Parses an expression embedded in an index declaration.</summary>
        /// <param name="position">Start of the term, updated after parsing.</param>
        /// <returns>Bound evaluator.</returns>
        internal Func<SqliteLogicalRow, object?> Term(ref int position)
        {
            _position = position;
            var result = Expression(0);
            position = _position;
            return result;
        }

        /// <summary>Creates the unsupported grammar diagnostic.</summary>
        /// <returns>The parse failure.</returns>
        private static NotSupportedException Unsupported() => new("Unsupported generated expression grammar.");

        /// <summary>Handles the decimal minimum value without first rounding its positive magnitude.</summary>
        /// <param name="token">Token following unary minus.</param>
        /// <returns>Whether the token is the unsigned magnitude of the signed minimum.</returns>
        /// <exception cref="NotSupportedException">A negated hexadecimal minimum exceeds the signed range.</exception>
        private static bool IsMinimumMagnitude(string token)
        {
            var digits = token.Replace("_", string.Empty, StringComparison.Ordinal).AsSpan();
            if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && digits["0x".Length..].TrimStart('0').SequenceEqual("8000000000000000"))
            {
                throw Unsupported();
            }

            return digits.TrimStart('0').SequenceEqual("9223372036854775808");
        }

        /// <summary>Returns the SQLite precedence level, or minus one for a term delimiter.</summary>
        /// <param name="op">Next token.</param>
        /// <returns>Bitwise operators share the level below addition.</returns>
        private static int Precedence(string op) => op switch
        {
            "+" or "-" => 1,
            "*" or "/" or "%" => ProductPrecedence,
            "||" => ConcatPrecedence,
            _ => SqliteBitwise.IsOperator(op) ? 0 : -1
        };

        /// <summary>Parses binary operations by descending precedence.</summary>
        /// <param name="minimum">Minimum operator precedence.</param>
        /// <returns>The bound expression.</returns>
        private Func<SqliteLogicalRow, object?> Expression(int minimum)
        {
            var left = Primary();
            while (_position < tokens.Length)
            {
                var op = tokens[_position];
                var precedence = Precedence(op);
                if (precedence < minimum)
                {
                    break;
                }

                Count();
                _position++;
                var first = left;
                var right = Expression(precedence + 1);
                if (minimum == 0 && op == "*" && tokens.AsSpan(_position) is ["+", ..])
                {
                    Count();
                    _position++;
                    var offset = Expression(ProductPrecedence);
                    left = row => SqliteGeneratedMath.Scale(first(row), right(row), offset(row));
                }
                else
                {
                    left = row => SqliteGeneratedMath.Binary(op, first(row), right(row));
                }
            }

            return left;
        }

        /// <summary>Parses literals, unary operators, calls and column references.</summary>
        /// <returns>The bound expression.</returns>
        private Func<SqliteLogicalRow, object?> Primary()
        {
            Count();
            if (_position >= tokens.Length)
            {
                throw Unsupported();
            }

            var token = tokens[_position];
            _position++;
            if (token == "-" && _position < tokens.Length && IsMinimumMagnitude(tokens[_position]))
            {
                _position++;
                object minimum = long.MinValue;
                return _ => minimum;
            }

            if (token is "+" or "-" or "~")
            {
                var operand = Primary();
                return row => SqliteGeneratedMath.Unary(token, operand(row));
            }

            if (token == "(")
            {
                var nested = Expression(0);
                Require(")");
                return nested;
            }

            return LiteralOrCall(token);
        }

        /// <summary>Binds a literal, column, or function call.</summary>
        /// <param name="token">Initial token.</param>
        /// <returns>The evaluator.</returns>
        private Func<SqliteLogicalRow, object?> LiteralOrCall(string token)
        {
            if (token.Equals("NULL", StringComparison.OrdinalIgnoreCase))
            {
                return static _ => null;
            }

            if (token.StartsWith('\''))
            {
                var text = token[1..^1].Replace("''", "'", StringComparison.Ordinal);
                return _ => text;
            }

            if (SqliteDdlDefault.IsBlobToken(token))
            {
                var bytes = SqliteDdlDefault.ReadBlob(token);
                return _ => bytes.Clone();
            }

            if (char.IsAsciiDigit(token[0]) || token[0] == '.')
            {
                var number = SqliteDdlDefault.ReadNumericLiteral(token);
                return _ => number;
            }

            return Call(token);
        }

        /// <summary>Binds a column reference or function call.</summary>
        /// <param name="token">Identifier token.</param>
        /// <returns>The evaluator.</returns>
        private Func<SqliteLogicalRow, object?> Call(string token)
        {
            var name = SqliteDdlTokens.Identifier(token);
            if (_position >= tokens.Length || tokens[_position] != "(")
            {
                return resolve(name);
            }

            _position++;
            var arguments = new List<Func<SqliteLogicalRow, object?>>();
            if (_position < tokens.Length && tokens[_position] != ")")
            {
                do
                {
                    arguments.Add(Expression(0));
                    if (_position >= tokens.Length || tokens[_position] != ",")
                    {
                        break;
                    }

                    _position++;
                }
                while (true);
            }

            Require(")");
            return functions.Bind(name, arguments.ToArray());
        }

        /// <summary>Consumes a required punctuation token.</summary>
        /// <param name="value">Expected punctuation.</param>
        private void Require(string value)
        {
            if (_position >= tokens.Length || tokens[_position] != value)
            {
                throw Unsupported();
            }

            _position++;
        }

        /// <summary>Bounds both parse nesting and resulting evaluator depth.</summary>
        /// <exception cref="NotSupportedException">The node limit is exceeded.</exception>
        private void Count()
        {
            _nodes++;
            if (_nodes > MaximumNodes)
            {
                throw new NotSupportedException("Generated expression complexity limit exceeded.");
            }
        }
    }
}
