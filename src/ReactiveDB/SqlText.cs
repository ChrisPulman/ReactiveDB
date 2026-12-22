// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Ordinal, null-propagating SQL text operations.</summary>
internal static class SqlText
{
    /// <summary>Resolves an ordinal text predicate shared by scalar and batch evaluation.</summary>
    /// <param name="name">Uppercase SQL function name.</param>
    /// <returns>Ordinal predicate, or null for another function.</returns>
    internal static Func<string, string, bool>? Ordinal(string name) => name switch
    {
        "STARTS_WITH" or "PREFIX" => static (text, part) => text.StartsWith(part, StringComparison.Ordinal),
        "ENDS_WITH" or "SUFFIX" => static (text, part) => text.EndsWith(part, StringComparison.Ordinal),
        "CONTAINS" => static (text, part) => text.Contains(part, StringComparison.Ordinal),
        _ => null,
    };

    /// <summary>Binds supported text functions.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Bound operation, or null for an unrelated function.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        var operation = Ordinal(name);
        if (operation is null)
        {
            return BindOther(name, args);
        }

        if (args.Count != 2)
        {
            throw new FormatException($"{name} requires two arguments.");
        }

        return row => args[0](row) is { } text && args[1](row) is { } part
            ? SqlComparison.Box(operation(SqlMath.Text(text)!, SqlMath.Text(part)!))
            : null;
    }

    /// <summary>Counts Unicode scalar values, including supplementary characters.</summary>
    /// <param name="value">Text input.</param>
    /// <returns>Number of code points.</returns>
    internal static long Length(string value)
    {
        long count = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            count++;
        }

        return count;
    }

    /// <summary>Finds the first ordinal match in scalar coordinates.</summary>
    /// <param name="text">Text to search.</param>
    /// <param name="part">Text to find.</param>
    /// <returns>The one-based position, or zero when absent.</returns>
    internal static int Position(string text, string part)
    {
        var index = text.IndexOf(part, StringComparison.Ordinal);
        if (index < 0)
        {
            return 0;
        }

        var position = 1;
        foreach (var rune in text.AsSpan(0, index).EnumerateRunes())
        {
            position++;
        }

        return position;
    }

    /// <summary>Resolves other text functions.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>A bound operation or null.</returns>
    private static Func<T, object?>? BindOther<T>(string name, List<Func<T, object?>> args) =>
        SqlLike.Bind(name, args) ?? BindPosition(name, args) ?? SqlJsonCompact.Bind(name, args) ?? SqlEditDistance.Bind(name, args) ?? SqlRegex.Bind(name, args)
        ?? SqlBlob.Bind(name, args) ?? SqlTextSplit.Bind(name, args) ?? SqlTextSlice.Bind(name, args) ?? SqlByteSize.Bind(name, args);

    /// <summary>Binds one-based Unicode scalar positions.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>The bound operation or null for another function.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    private static Func<T, object?>? BindPosition<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("INSTR" or "STRPOS"))
        {
            return null;
        }

        if (args.Count != 2)
        {
            throw new FormatException($"{name} requires two arguments.");
        }

        return row => args[0](row) is { } text && args[1](row) is { } part
            ? Position(SqlMath.Text(text)!, SqlMath.Text(part)!)
            : null;
    }
}
