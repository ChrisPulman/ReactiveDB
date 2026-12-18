// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>An immutable preorder schema row using format numeric identifiers.</summary>
/// <param name="Name">The name.</param>
/// <param name="Path">Names excluding the root.</param>
/// <param name="Depth">The root-relative depth.</param>
/// <param name="PhysicalType">Physical type.</param>
/// <param name="TypeLength">Fixed length.</param>
/// <param name="Repetition">Repetition.</param>
/// <param name="ChildCount">Immediate children.</param>
/// <param name="Precision">Decimal precision.</param>
/// <param name="Scale">Decimal scale.</param>
/// <param name="ConvertedType">Converted type.</param>
/// <param name="LogicalType">Logical union identifier.</param>
/// <param name="FieldId">Field identifier.</param>
[System.Diagnostics.DebuggerDisplay("Name = {Name}; Depth = {Depth}")]
public sealed record ParquetSchemaRow(
    string Name,
    IReadOnlyList<string> Path,
    int Depth,
    long? PhysicalType,
    long? TypeLength,
    long? Repetition,
    long ChildCount,
    long? Precision,
    long? Scale,
    long? ConvertedType,
    int? LogicalType,
    long? FieldId)
{
    /// <summary>Gets the optional child count as stored in the footer.</summary>
    internal long? QueryChildCount { get; init; }

    /// <summary>Gets the complete logical annotation label.</summary>
    internal string? QueryLogicalType { get; init; }

    /// <summary>Gets the validated finite vector length.</summary>
    internal long? VectorLength { get; init; }
}
