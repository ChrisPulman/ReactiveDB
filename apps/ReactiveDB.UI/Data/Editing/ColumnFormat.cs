// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>The rules for the values of one column.</summary>
/// <param name="Kind">How values are typed.</param>
/// <param name="Storage">CLR type that the source returns and accepts.</param>
internal sealed record ColumnFormat(ValueKind Kind, Type Storage)
{
    /// <summary>Gets the smallest whole number.</summary>
    internal BigInteger Minimum { get; init; }

    /// <summary>Gets the largest whole number.</summary>
    internal BigInteger Maximum { get; init; }

    /// <summary>Gets the largest number of characters or bytes, or zero without a limit.</summary>
    internal int Length { get; init; }

    /// <summary>Gets the largest number of digits, or zero without a limit.</summary>
    internal int Precision { get; init; }

    /// <summary>Gets the largest number of digits after the decimal point, which applies when <see cref="Precision"/> is not zero.</summary>
    internal int Scale { get; init; }

    /// <summary>Gets a value indicating whether every server of the adapter has a type whose text the server converts. Other types of that kind belong to one database.</summary>
    internal bool IsBuiltIn { get; init; }

    /// <summary>Gets a value indicating whether a column that keeps the type of each value also keeps exact numbers and dates.</summary>
    internal bool HasExactTypes { get; init; }

    /// <summary>Gets the names a value can have, or an empty list when it can be anything.</summary>
    internal IReadOnlyList<string> Choices { get; init; } = [];
}
