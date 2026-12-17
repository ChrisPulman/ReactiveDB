// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds conversions using the declaration of a reference expression.</summary>
internal static class SqlCastToType
{
    /// <summary>Resolves a target without evaluating its value.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="args">Source and type reference readers.</param>
    /// <returns>Conversion retaining the target declaration.</returns>
    /// <exception cref="FormatException">Invalid arity or an unknown target type.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        const int pair = 2;
        if (args.Count != pair)
        {
            throw new FormatException("CAST_TO_TYPE requires exactly two arguments.");
        }

        var declaration = SqlCastReader<T>.TypeOf(args[1].Target);
        if (declaration is null or "NULL")
        {
            throw new FormatException("CAST_TO_TYPE requires a reference with a declared type.");
        }

        var target = new SqlColumn($"value {declaration}", [], []);
        var source = args[0];
        return SqlDeclaredReader<T>.Bind(row => target.ConvertValue(source(row)), declaration);
    }
}
