// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds date addition to the shared SQL arithmetic implementation.</summary>
internal static class SqlDateAdd
{
    /// <summary>Validates addition arity before enumerating input.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="args">Temporal and offset operands.</param>
    /// <returns>Bound addition.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count != 2)
        {
            throw new FormatException("DATE_ADD requires two arguments.");
        }

        return row => SqlMath.Binary(args[0](row), args[1](row), "+");
    }
}
