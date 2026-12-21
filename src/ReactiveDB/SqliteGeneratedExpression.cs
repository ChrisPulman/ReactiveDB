// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO;

namespace ReactiveDB;

/// <summary>Compiles a bounded subset of SQLite generated expressions.</summary>
internal static class SqliteGeneratedExpression
{
    /// <summary>Binds column references and supported generated expression operations.</summary>
    /// <param name="sql">Expression text.</param>
    /// <param name="resolve">Column accessor resolver.</param>
    /// <returns>The compiled row evaluator.</returns>
    /// <exception cref="NotSupportedException">The expression is unsupported or exceeds the bounds.</exception>
    internal static Func<SqliteLogicalRow, object?> Bind(string sql, Func<string, Func<SqliteLogicalRow, object?>> resolve)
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
            return new Parser(SqliteDdlTokens.Tokenize(sql), resolve).Parse();
        }
        catch (InvalidDataException exception)
        {
            throw new NotSupportedException("Malformed generated expression.", exception);
        }
    }

    /// <summary>Owns one bounded recursive descent parse.</summary>
    /// <param name="tokens">Raw SQL tokens.</param>
    /// <param name="resolve">Column resolver.</param>
    private sealed class Parser(string[] tokens, Func<string, Func<SqliteLogicalRow, object?>> resolve)
    {
        /// <summary>Maximum parsed nodes, including long operator chains.</summary>
        private const int MaximumNodes = 64;

        /// <summary>Multiplication precedence and concatenation token width.</summary>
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

        /// <summary>Creates the unsupported grammar diagnostic.</summary>
        /// <returns>The parse failure.</returns>
        private static NotSupportedException Unsupported() => new("Unsupported generated expression grammar.");

        /// <summary>Parses binary operations by descending precedence.</summary>
        /// <param name="minimum">Minimum operator precedence.</param>
        /// <returns>The bound expression.</returns>
        private Func<SqliteLogicalRow, object?> Expression(int minimum)
        {
            var left = Primary();
            while (_position < tokens.Length)
            {
                var op = tokens[_position];
                var precedence = op switch { "+" or "-" => 1, "*" or "/" or "%" => ProductPrecedence, "||" => ConcatPrecedence, _ => -1 };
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
            if (token == "-" && _position < tokens.Length && tokens[_position].AsSpan().TrimStart('0').SequenceEqual("9223372036854775808"))
            {
                _position++;
                object minimum = long.MinValue;
                return _ => minimum;
            }

            if (token is "+" or "-")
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

            if (long.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var integer))
            {
                object boxed = integer;
                return _ => boxed;
            }

            if ((char.IsAsciiDigit(token[0]) || token[0] == '.') && double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var real))
            {
                object boxed = real;
                return _ => boxed;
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
            return SqliteGeneratedFunctions.Bind(name, arguments.ToArray());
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
