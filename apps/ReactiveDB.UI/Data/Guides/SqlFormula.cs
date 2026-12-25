// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Checks SQL expressions written by the user before they become a part of a statement.</summary>
internal static class SqlFormula
{
    /// <summary>Accepts one complete expression.</summary>
    /// <param name="text">Text written by the user.</param>
    /// <returns>The expression without surrounding white space.</returns>
    /// <exception cref="ArgumentException">The text is not one expression. The message can be shown as it is.</exception>
    internal static string Check(string? text)
    {
        var formula = Require.Text(text, "Enter a formula, such as quantity * price.");
        Require.That(!formula.Contains("--", StringComparison.Ordinal) && !formula.Contains("/*", StringComparison.Ordinal), "A formula cannot contain comments.");
        var tokens = new SqlTokens(formula);
        var depth = 0;
        while (tokens.MoveNext())
        {
            Require.That(!tokens.Is(";"), "A formula cannot contain a semicolon.");
            if (tokens.Is("("))
            {
                depth++;
            }
            else if (tokens.Is(")"))
            {
                depth--;
                Require.That(depth >= 0, "A closing parenthesis has no opening one.");
            }
        }

        Require.That(depth == 0, "Close every parenthesis of the formula.");
        return formula;
    }
}
