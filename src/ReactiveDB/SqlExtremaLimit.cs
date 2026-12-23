// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Validates constant result counts for extrema aggregates.</summary>
internal static class SqlExtremaLimit
{
    /// <summary>Maximum input length for a count expression.</summary>
    private const int MaximumLength = 4096;

    /// <summary>Maximum parenthesis nesting in a count expression.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Diagnostic for unsupported count expressions.</summary>
    private const string Error = "The extrema limit must be a positive integer.";

    /// <summary>Operators and type names permitted in a count expression.</summary>
    private static readonly FrozenSet<string> Tokens = new[]
    {
        "+", "-", "*", "/", "//", "%", "(", ")", "::", "CAST", "AS", "TINYINT", "SMALLINT", "INTEGER", "INT", "BIGINT", "HUGEINT",
        "UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT", "UHUGEINT", "BIGNUM",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Checks aggregate arity and binds an optional result count.</summary>
    /// <param name="operation">Aggregate name.</param>
    /// <param name="parts">Split arguments.</param>
    /// <param name="ranked">Whether the first argument also supplies the ordering key.</param>
    /// <returns>Positive count or zero for scalar selection.</returns>
    /// <exception cref="FormatException">The argument count or limit is invalid.</exception>
    internal static int Bind(string operation, string[] parts, bool ranked)
    {
        const int pair = 2;
        const int triple = 3;
        if (parts.Length is < pair or > triple || (parts.Length == triple && (ranked || operation.EndsWith("_NULL", StringComparison.Ordinal))))
        {
            throw new FormatException("Invalid number of extrema arguments.");
        }

        return ranked || parts.Length == triple ? Parse(parts[^1]) : 0;
    }

    /// <summary>Parses a bounded constant integer expression.</summary>
    /// <param name="text">SQL expression.</param>
    /// <returns>Positive count.</returns>
    /// <exception cref="FormatException">The expression is invalid, unsafe or outside the count range.</exception>
    internal static int Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaximumLength)
        {
            throw new FormatException(Error);
        }

        try
        {
            if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var literal))
            {
                return literal > 0 ? literal : throw new FormatException(Error);
            }

            Validate(text);
            var reader = new SqlExpression<object>(text, []).Bind();
            return CheckedCount(Integer(reader(default!)));
        }
        catch (Exception error) when (error is FormatException or OverflowException or ArgumentException or InvalidOperationException or DivideByZeroException)
        {
            throw new FormatException(Error, error);
        }
    }

    /// <summary>Validates an evaluated integer count.</summary>
    /// <param name="integer">Exact result.</param>
    /// <returns>Count in the supported range.</returns>
    /// <exception cref="FormatException">The count is outside the positive Int32 range.</exception>
    private static int CheckedCount(BigInteger integer) =>
        integer > 0 && integer <= int.MaxValue ? (int)integer : throw new FormatException(Error);

    /// <summary>Restricts evaluation to integer literals, arithmetic, grouping and integer casts.</summary>
    /// <param name="text">Untrusted expression text.</param>
    /// <exception cref="FormatException">An unsupported token or invalid grouping is present.</exception>
    private static void Validate(string text)
    {
        var remaining = text.AsSpan();
        var depth = 0;
        while (!(remaining = remaining.TrimStart()).IsEmpty)
        {
            var token = SqlScalarToken.Read(remaining);
            if (!Allowed(token))
            {
                throw new FormatException(Error);
            }

            if (token == "(")
            {
                depth++;
                if (depth > MaximumDepth)
                {
                    throw new FormatException(Error);
                }
            }
            else if (token == ")")
            {
                depth--;
                if (depth < 0)
                {
                    throw new FormatException(Error);
                }
            }

            remaining = remaining[token.Length..];
        }

        if (depth != 0)
        {
            throw new FormatException(Error);
        }
    }

    /// <summary>Recognizes safe arithmetic and integer-cast tokens.</summary>
    /// <param name="token">SQL token.</param>
    /// <returns>Whether the token is allowed.</returns>
    private static bool Allowed(string token)
    {
        if (token.AsSpan().IndexOfAnyExceptInRange('0', '9') < 0)
        {
            return true;
        }

        return Tokens.Contains(token);
    }

    /// <summary>Reads an exact integral result without accepting floating point or fixed point values.</summary>
    /// <param name="value">Evaluated constant.</param>
    /// <returns>Integer value, or zero for an unsupported type.</returns>
    private static BigInteger Integer(object? value) => value switch
    {
        BigInteger integer => integer,
        Int128 integer => (BigInteger)integer,
        UInt128 integer => (BigInteger)integer,
        sbyte or byte or short or ushort or int or uint or long or ulong => new BigInteger(Convert.ToDecimal(value, CultureInfo.InvariantCulture)),
        _ => BigInteger.Zero,
    };
}
