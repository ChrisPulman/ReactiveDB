// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Unicode code point and grapheme functions.</summary>
internal static class SqlTextCode
{
    /// <summary>Binds a unary text code function.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>A bound function or null.</returns>
    /// <exception cref="FormatException">The argument count is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("ASCII" or "UNICODE" or "ORD" or "CHR" or "LENGTH_GRAPHEME"))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException($"{name} requires one argument.");
        }

        return row => args[0](row) is { } value ? Apply(name, value) : null;
    }

    /// <summary>Evaluates a code point or grapheme operation.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="value">Non-null argument.</param>
    /// <returns>The computed value.</returns>
    private static object Apply(string name, object value)
    {
        if (name == "CHR")
        {
            return new Rune(Convert.ToInt32(value, CultureInfo.InvariantCulture)).ToString();
        }

        var text = SqlMath.Text(value)!;
        if (name == "LENGTH_GRAPHEME")
        {
            return StringInfo.ParseCombiningCharacters(text).Length;
        }

        if (text.Length == 0)
        {
            return name == "ASCII" ? 0 : -1;
        }

        return Rune.GetRuneAt(text, 0).Value;
    }
}
