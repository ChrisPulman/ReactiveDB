// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes a scalar result without making it a coercion target for lazy branches or unpivot.</summary>
/// <typeparam name="T">Source row.</typeparam>
/// <param name="read">Bound scalar.</param>
/// <param name="type">Projected SQL type.</param>
internal sealed class SqlProjectionReader<T>(Func<T, object?> read, string type)
{
    /// <summary>Gets the reader without its type.</summary>
    internal Func<T, object?> Source => read;

    /// <summary>Gets the type exposed by projections and type inspection.</summary>
    private string Declaration { get; } = type;

    /// <summary>Attaches a known result type while retaining dynamic evaluation for unknown inputs.</summary>
    /// <param name="reader">Scalar expression.</param>
    /// <param name="declaration">Result declaration when known.</param>
    /// <returns>Projection reader.</returns>
    internal static Func<T, object?> Bind(Func<T, object?> reader, string? declaration) =>
        declaration is null ? reader : new SqlProjectionReader<T>(reader, declaration).Read;

    /// <summary>Gets projection metadata without wrapping arithmetic readers used by the batch planner.</summary>
    /// <param name="target">Bound reader target.</param>
    /// <returns>Additional result metadata when known.</returns>
    internal static string? ResultType(object? target) => target switch
    {
        SqlBinaryReader<T> binary => binary.ResultType,
        SqlProjectionReader<T> scalar => scalar.Declaration,
        _ => null,
    };

    /// <summary>Attaches a collation below the type.</summary>
    /// <param name="policy">Collation of the values.</param>
    /// <returns>Projection reader with its collation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Func<T, object?> Collate(SqlTextPolicy policy) => Bind(SqlCollatedReader<T>.Inherit(read, policy), Declaration);

    /// <summary>Evaluates the original scalar exactly once.</summary>
    /// <param name="row">Source row.</param>
    /// <returns>Scalar result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private object? Read(T row) => read(row);
}
