// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Builds a target path as a failed conversion unwinds, without retaining input values.</summary>
internal static class SqlConversionPath
{
    /// <summary>Private key for a path assembled by this converter.</summary>
    private static readonly object TargetPath = new();

    /// <summary>Private key for a trusted shape description supplied by a converter.</summary>
    private static readonly object ShapeReason = new();

    /// <summary>Identifies a shape error at the target container without exposing source fields or values.</summary>
    /// <param name="reason">Fixed diagnostic describing the expected shape.</param>
    /// <returns>The exception at the current root.</returns>
    internal static FormatException Shape(string reason)
    {
        var failure = new FormatException($"Cannot convert nested value at $. {reason}");
        failure.Data[ShapeReason] = reason;
        return failure;
    }

    /// <summary>Prepends the canonical field or active member name.</summary>
    /// <param name="name">Declared name.</param>
    /// <param name="error">Child conversion failure.</param>
    /// <returns>The contextual failure.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FormatException Field(string name, FormatException error) =>
        Prepend($".{name}", error);

    /// <summary>Prepends a list, array or tuple position.</summary>
    /// <param name="index">Zero-based position.</param>
    /// <param name="error">Child conversion failure.</param>
    /// <returns>The contextual failure.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FormatException Index(int index, FormatException error) =>
        Prepend(string.Create(CultureInfo.InvariantCulture, $"[{index + 1}]"), error);

    /// <summary>Prepends an ordered map entry and component.</summary>
    /// <param name="index">Zero-based entry position.</param>
    /// <param name="key">Whether the key failed.</param>
    /// <param name="error">Child conversion failure.</param>
    /// <returns>The contextual failure.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FormatException Entry(int index, bool key, FormatException error) =>
        Prepend(string.Create(CultureInfo.InvariantCulture, $"[{index + 1}].{(key ? "key" : "value")}"), error);

    /// <summary>Appends only structured child paths, never arbitrary exception text.</summary>
    /// <param name="segment">Current target segment.</param>
    /// <param name="error">Child conversion failure.</param>
    /// <returns>A conversion error containing only the target path and any trusted reason.</returns>
    private static FormatException Prepend(string segment, FormatException error)
    {
        var path = segment + (string?)error.Data[TargetPath];

        // A converter can include source data in its exception. Do not attach it to the public error.
        FormatException result;
        if (error.Data[ShapeReason] is string reason)
        {
            result = new($"Cannot convert nested value at ${path}. {reason}");
            result.Data[ShapeReason] = reason;
        }
        else
        {
            result = new($"Cannot convert nested value at ${path}.");
        }

        result.Data[TargetPath] = path;
        return result;
    }
}
