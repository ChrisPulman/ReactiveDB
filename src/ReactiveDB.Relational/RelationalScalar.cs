// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace ReactiveDB;

/// <summary>A provider scalar result that distinguishes no row from a database null.</summary>
[System.Diagnostics.DebuggerDisplay("HasRow = {HasRow}, IsNull = {IsNull}")]
public readonly record struct RelationalScalar
{
    /// <summary>Initializes a new instance of the <see cref="RelationalScalar"/> struct.</summary>
    /// <param name="value">Provider result, where null means no row and <see cref="DBNull.Value"/> means database null.</param>
    internal RelationalScalar(object? value)
    {
        HasRow = value is not null;
        IsNull = value is DBNull;
        Value = value is DBNull ? null : value;
    }

    /// <summary>Gets whether the provider returned a row.</summary>
    public bool HasRow { get; }

    /// <summary>Gets whether the row contains a database null.</summary>
    public bool IsNull { get; }

    /// <summary>Gets the provider value, or null for a missing row or database null.</summary>
    public object? Value { get; }

    /// <summary>Tries to read an assignable provider value without converting it.</summary>
    /// <typeparam name="T">Requested type.</typeparam>
    /// <param name="value">The typed value on success, otherwise the default value of the requested type.</param>
    /// <returns>False for a missing row, database null or incompatible provider type.</returns>
    public bool TryGet<T>([MaybeNullWhen(false)] out T value)
    {
        if (Value is T typed)
        {
            value = typed;
            return true;
        }

        value = default;
        return false;
    }
}
