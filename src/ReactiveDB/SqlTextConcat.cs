// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Joins scalar values with a separator.</summary>
internal static class SqlTextConcat
{
    /// <summary>Binds separator concatenation.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>The reader, or null for other functions.</returns>
    /// <exception cref="FormatException">The function has too few arguments.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "CONCAT_WS")
        {
            return SqlUrlCodec.Bind(name, args);
        }

        if (args.Count < 2)
        {
            throw new FormatException("CONCAT_WS requires a separator and at least one value.");
        }

        return row => Join(args, row);
    }

    /// <summary>Skips null values and preserves empty strings.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Bound arguments.</param>
    /// <param name="row">Current row.</param>
    /// <returns>Joined text or null for a null separator.</returns>
    private static string? Join<T>(List<Func<T, object?>> args, T row)
    {
        if (args[0](row) is not { } separator)
        {
            return null;
        }

        var delimiter = Text(separator);
        var result = new StringBuilder();
        var hasValue = false;
        for (var i = 1; i < args.Count; i++)
        {
            if (args[i](row) is not { } value)
            {
                continue;
            }

            if (hasValue)
            {
                _ = result.Append(delimiter);
            }

            _ = result.Append(Text(value));
            hasValue = true;
        }

        return result.ToString();
    }

    /// <summary>Uses the same invariant scalar notation as a text cast.</summary>
    /// <param name="value">Non-null scalar.</param>
    /// <returns>Text representation.</returns>
    private static string? Text(object value) => value switch
    {
        true => "true",
        false => "false",
        _ => SqlTemporal.Format(value),
    };
}
