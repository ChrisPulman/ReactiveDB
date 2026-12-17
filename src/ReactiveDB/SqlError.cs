// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds explicit scalar errors.</summary>
internal static class SqlError
{
    /// <summary>Creates a reader that throws the supplied message.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>The reader, or null for another function or arity.</returns>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args) =>
        name == "ERROR" && args.Count == 1
            ? SqlDeclaredReader<T>.Bind(row => args[0](row) is { } message ? throw new FormatException(SqlMath.Text(message)) : null, "NULL")
            : null;
}
