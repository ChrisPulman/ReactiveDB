// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Retains a literal's typed value when it becomes a projected field.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="value">Parsed literal including untyped null.</param>
internal sealed class SqlLiteralReader<T>(object? value)
{
    /// <summary>Gets the parsed value.</summary>
    internal object? Value { get; } = value;

    /// <summary>Reads the constant without evaluating a row expression.</summary>
    /// <param name="row">Unused input.</param>
    /// <returns>Bound literal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal object? Read(T row) => Value;

    /// <summary>Reports the scalar declaration only when the field is projected.</summary>
    /// <returns>SQL declaration or the untyped null marker.</returns>
    internal string Declaration()
    {
        if (Value is null)
        {
            return "NULL";
        }

        SqlInferredType type = default;
        type.Observe(Value, 0);
        return type.Declaration();
    }
}
