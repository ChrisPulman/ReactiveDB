// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Renders stable names for bound SQL expressions without reading row values.</summary>
internal static class SqlAlias
{
    /// <summary>Names an expression using its binding or generated expression text.</summary>
    /// <param name="expression">Validated operand text.</param>
    /// <returns>Visible expression name.</returns>
    internal static string Name(string expression)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        const int maximumDepth = 256;
        return Render(expression, maximumDepth);
    }

    /// <summary>Formats one expression within the parser nesting budget.</summary>
    /// <param name="expression">Validated text.</param>
    /// <param name="remaining">Remaining nesting budget.</param>
    /// <returns>Generated name.</returns>
    /// <exception cref="FormatException">The nesting budget is exceeded.</exception>
    private static string Render(ReadOnlySpan<char> expression, int remaining)
    {
        if (remaining <= 0)
        {
            throw new FormatException("Expression name exceeds the maximum nesting depth.");
        }

        expression = expression.Trim();
        if (expression[0] == '(' && SqlNesting.Close(expression, 1) == expression.Length - 1)
        {
            return Render(expression[1..^1], remaining - 1);
        }

        var (split, symbol) = FindOperator(expression);

        if (split >= 0)
        {
            return $"({Render(expression[..split], remaining - 1)} {symbol} {Render(expression[(split + symbol.Length)..], remaining - 1)})";
        }

        return expression.Equals("null", StringComparison.OrdinalIgnoreCase) ? "NULL" : expression.ToString();
    }

    /// <summary>Finds the outermost binary operator in a validated expression.</summary>
    /// <param name="expression">Validated expression text.</param>
    /// <returns>Operator position and symbol.</returns>
    private static (int Split, string Symbol) FindOperator(ReadOnlySpan<char> expression)
    {
        var depth = 0;
        var operand = false;
        var split = -1;
        var strength = int.MaxValue;
        var symbol = string.Empty;
        for (var offset = 0; offset < expression.Length;)
        {
            var rest = expression[offset..].TrimStart();
            var index = expression.Length - rest.Length;
            var matches = SqlGrammar.ScalarToken.EnumerateMatches(rest);
            _ = matches.MoveNext();
            var token = rest[..matches.Current.Length].ToString();
            offset = index + token.Length;
            depth += Depth(token);
            if (depth == 0 && operand && SqlGrammar.Precedence.TryGetValue(token, out var precedence) && precedence <= strength)
            {
                split = index;
                strength = precedence;
                symbol = token;
            }

            operand = !SqlGrammar.Precedence.ContainsKey(token) && token is not ("(" or "[" or ",");
        }

        return (split, symbol);
    }

    /// <summary>Returns the nesting adjustment of a lexical token.</summary>
    /// <param name="token">Current token.</param>
    /// <returns>Change in nesting depth.</returns>
    private static int Depth(string token) => token switch
    {
        "(" or "[" => 1,
        ")" or "]" => -1,
        _ => 0,
    };
}
