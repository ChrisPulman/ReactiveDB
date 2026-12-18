// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds unnamed heterogeneous tuple construction.</summary>
internal static class SqlRow
{
    /// <summary>Binds ROW or returns null for unrelated functions.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Tuple reader or null.</returns>
    /// <exception cref="FormatException">No arguments were supplied.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "ROW")
        {
            return null;
        }

        if (args.Count == 0)
        {
            throw new FormatException("ROW requires at least one argument.");
        }

        return row =>
        {
            var values = new object?[args.Count];
            for (var index = 0; index < args.Count; index++)
            {
                values[index] = args[index](row);
            }

            return new SqlTuple(values);
        };
    }
}
