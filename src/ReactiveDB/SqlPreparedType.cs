// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains a validated prepared parameter declaration and its existing SQL converter.</summary>
/// <param name="column">Unconstrained synthetic column with the declared parameter type.</param>
internal sealed class SqlPreparedType(SqlColumn column)
{
    /// <summary>Binds a scalar, list, map or struct using ordinary column declaration rules.</summary>
    /// <param name="declaration">Complete unconstrained parameter type.</param>
    /// <returns>Validated type and converter.</returns>
    /// <exception cref="FormatException">The type is invalid or includes column constraints.</exception>
    internal static SqlPreparedType Bind(string declaration)
    {
        var checks = new List<string>();
        var references = new List<SqlReference>();
        var column = new SqlColumn($"parameter {declaration.Trim()}", checks, references);
        if (column.Primary || column.Required || column.Unique || column.DefaultLiteral is not null || checks.Count != 0 || references.Count != 0)
        {
            throw new FormatException("Prepared parameter declarations require unconstrained SQL types.");
        }

        return new(column);
    }

    /// <summary>Applies the validated declared type without formatting values into SQL text.</summary>
    /// <param name="value">Non-null evaluated argument.</param>
    /// <returns>Converted immutable SQL value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object? Convert(object value) => column.ConvertValue(value);
}
