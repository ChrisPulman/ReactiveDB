// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>A column that both relations have.</summary>
/// <param name="Name">Name in the left relation.</param>
/// <param name="Left">Position in the left relation.</param>
/// <param name="Right">Position in the right relation.</param>
/// <param name="LeftFormat">Rules of the left column.</param>
/// <param name="RightFormat">Rules of the right column.</param>
/// <param name="IsPadded">Whether one of them fills text with spaces.</param>
internal sealed record CompareColumn(string Name, int Left, int Right, ColumnFormat LeftFormat, ColumnFormat RightFormat, bool IsPadded)
{
    /// <summary>Compares the values of two rows.</summary>
    /// <param name="left">Row of the left relation.</param>
    /// <param name="right">Row of the right relation.</param>
    /// <returns>Whether both values mean the same.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool AreEqual(object?[] left, object?[] right) => ValueComparer.Equivalent(Plain(left[Left], RightFormat), Plain(right[Right], LeftFormat));

    /// <summary>Prepares a key value of the left relation.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>A value that <see cref="KeyValue"/> can order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object LeftKey(object value) => Key(value, RightFormat);

    /// <summary>Prepares a key value of the right relation.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>A value that <see cref="KeyValue"/> can order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object RightKey(object value) => Key(value, LeftFormat);

    /// <summary>Converts a key value. Text, which SQLite also returns for its own dates, is read as the type of the other side when that returns a UUID, a date or a time.</summary>
    /// <param name="value">Stored value.</param>
    /// <param name="other">Rules of the other column.</param>
    /// <returns>The value to order.</returns>
    private object Key(object value, ColumnFormat other)
    {
        var plain = Plain(value, other)!;
        var converts = plain is string && other.Storage != typeof(string)
            && other.Kind is ValueKind.Identifier or ValueKind.Date or ValueKind.Time or ValueKind.Timestamp or ValueKind.Instant;
        var parsed = converts ? ValueParser.Parse((string)plain, other, null, CultureInfo.InvariantCulture).Value : null;
        return KeyValue.Normalize(parsed ?? plain);
    }

    /// <summary>Removes the spaces that fill text of a fixed length, and reads a time without a zone as UTC when the other side has zones.</summary>
    /// <param name="value">Stored value.</param>
    /// <param name="other">Format of the other side.</param>
    /// <returns>Comparable value.</returns>
    private object? Plain(object? value, ColumnFormat other) => value switch
    {
        string text when IsPadded => text.TrimEnd(' '),
        DateTime { Kind: DateTimeKind.Unspecified } time when other.Kind is ValueKind.Instant => DateTime.SpecifyKind(time, DateTimeKind.Utc),
        _ => value,
    };
}
