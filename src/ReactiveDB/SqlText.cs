// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Ordinal, null-propagating SQL text operations.</summary>
internal static class SqlText
{
    /// <summary>Binds supported text functions.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Bound operation, or null for an unrelated function.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        Func<string, string, bool>? operation = name switch
        {
            "STARTS_WITH" => static (text, part) => text.StartsWith(part, StringComparison.Ordinal),
            "ENDS_WITH" => static (text, part) => text.EndsWith(part, StringComparison.Ordinal),
            "CONTAINS" => static (text, part) => text.Contains(part, StringComparison.Ordinal),
            _ => null,
        };
        if (operation is null)
        {
            return SqlJsonCompact.Bind(name, args) ?? SqlEditDistance.Bind(name, args) ?? SqlRegex.Bind(name, args) ?? SqlBlob.Bind(name, args)
                ?? SqlTextSplit.Bind(name, args) ?? SqlTextSlice.Bind(name, args) ?? SqlByteSize.Bind(name, args);
        }

        if (args.Count != 2)
        {
            throw new FormatException($"{name} requires two arguments.");
        }

        return row => args[0](row) is { } text && args[1](row) is { } part
            ? SqlComparison.Box(operation(SqlMath.Text(text)!, SqlMath.Text(part)!))
            : null;
    }
}
