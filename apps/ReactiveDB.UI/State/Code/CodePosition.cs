// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Place between two characters of a text.</summary>
/// <param name="Line">Zero-based line.</param>
/// <param name="Column">Characters before the place in that line.</param>
internal readonly record struct CodePosition(int Line, int Column) : IComparable<CodePosition>
{
    /// <summary>Compares two places.</summary>
    /// <param name="left">First place.</param>
    /// <param name="right">Second place.</param>
    /// <returns>Whether the first one comes earlier.</returns>
    public static bool operator <(CodePosition left, CodePosition right) => left.CompareTo(right) < 0;

    /// <summary>Compares two places.</summary>
    /// <param name="left">First place.</param>
    /// <param name="right">Second place.</param>
    /// <returns>Whether the first one comes later.</returns>
    public static bool operator >(CodePosition left, CodePosition right) => left.CompareTo(right) > 0;

    /// <summary>Compares two places.</summary>
    /// <param name="left">First place.</param>
    /// <param name="right">Second place.</param>
    /// <returns>Whether the first one does not come later.</returns>
    public static bool operator <=(CodePosition left, CodePosition right) => left.CompareTo(right) <= 0;

    /// <summary>Compares two places.</summary>
    /// <param name="left">First place.</param>
    /// <param name="right">Second place.</param>
    /// <returns>Whether the first one does not come earlier.</returns>
    public static bool operator >=(CodePosition left, CodePosition right) => left.CompareTo(right) >= 0;

    /// <inheritdoc/>
    public int CompareTo(CodePosition other) => Line == other.Line ? Column.CompareTo(other.Column) : Line.CompareTo(other.Line);
}
