// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Carries a materialized column type across derived projections.</summary>
/// <typeparam name="T">Row type.</typeparam>
/// <param name="read">Materialized value selector.</param>
/// <param name="declaration">Validated SQL type.</param>
internal sealed class SqlDeclaredReader<T>(Func<T, object?> read, string declaration)
{
    /// <summary>Gets the declared SQL type.</summary>
    internal string Declaration { get; } = declaration;

    /// <summary>Gets the original arithmetic only when declaration binding preserved its evaluator.</summary>
    internal SqlBinaryReader<T>? Arithmetic => read.Target as SqlBinaryReader<T>;

    /// <summary>Gets the reader without its declaration.</summary>
    internal Func<T, object?> Source => read;

    /// <summary>Gets a known constant value retained without evaluating row expressions.</summary>
    internal object? Constant { get; init; }

    /// <summary>Retains a known type when rebinding an existing column.</summary>
    /// <param name="read">Materialized value selector.</param>
    /// <param name="type">Optional declared target.</param>
    /// <returns>Selector with its type metadata.</returns>
    internal static Func<T, object?> Bind(Func<T, object?> read, string? type) =>
        type is null ? read : new SqlDeclaredReader<T>(read, type).Read;

    /// <summary>Attaches a collation below the declaration.</summary>
    /// <param name="policy">Collation of the values.</param>
    /// <returns>Selector with its type and collation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Func<T, object?> Collate(SqlTextPolicy policy) => new SqlDeclaredReader<T>(SqlCollatedReader<T>.Inherit(read, policy), Declaration) { Constant = Constant }.Read;

    /// <summary>Reads the existing value without converting it again.</summary>
    /// <param name="row">Source row.</param>
    /// <returns>Materialized value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object? Read(T row) => read(row);
}
