// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Explains SQL types in everyday words.</summary>
internal static class TypeMeaning
{
    /// <summary>Largest value of whole numbers by the number of bits, as words.</summary>
    private static readonly FrozenDictionary<int, string> Limits = new Dictionary<int, string>
    {
        [8] = "Small whole number, up to 127",
        [16] = "Whole number, up to 32,767",
        [24] = "Whole number, up to 8 million",
        [32] = "Whole number, up to 2 billion",
        [64] = "Large whole number",
        [128] = "Very large whole number",
    }.ToFrozenDictionary();

    /// <summary>Explains a type.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="dialect">Source of the type, because some names mean different things.</param>
    /// <returns>A short text, or an empty one for types that have no simpler name.</returns>
    internal static string Of(string type, ISqlDialect dialect)
    {
        var upper = type.Trim().ToUpperInvariant();
        return upper switch
        {
            [.., '[', ']'] => "List of values",
            "BIT" when dialect == SqlDialects.Native => "Sequence of bits",
            "INTEGER" when dialect == SqlDialects.Sqlite => "Whole number",
            _ when upper.StartsWith('U') && Shape(type).Family is TypeFamily.Integer => "Whole number without minus sign",
            _ when upper.StartsWith("STRUCT", StringComparison.Ordinal) => "Named values together",
            _ when upper.StartsWith("MAP", StringComparison.Ordinal) => "Keys with values",
            _ when upper.StartsWith("UNION", StringComparison.Ordinal) => "One of several kinds of values",
            "INTERVAL" => "Length of time",
            "GEOMETRY" => "Shapes and places",
            "VARIANT" => "Any value",
            _ => Of(Shape(type)),
        };
    }

    /// <summary>Reads the kind and size of a type.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Kind and size.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TypeShape Shape(string type) => TypeShape.Of(TypeText.Parse(type, FrozenDictionary<string, string>.Empty));

    /// <summary>Explains a kind of value.</summary>
    /// <param name="shape">Kind and size.</param>
    /// <returns>A short text, or an empty one.</returns>
    private static string Of(TypeShape shape) => shape.Family switch
    {
        TypeFamily.Text when shape.Size == int.MaxValue => "Text of any length",
        TypeFamily.Text => $"Text, up to {shape.Size:N0} characters",
        TypeFamily.Integer => Limits.GetValueOrDefault(shape.Size, "Whole number"),
        TypeFamily.Decimal when shape.Size == int.MaxValue => "Exact number",
        TypeFamily.Decimal => shape.Scale switch { 0 => "Exact whole number", 1 => "Exact number with 1 decimal", _ => $"Exact number with {shape.Scale} decimals" },
        TypeFamily.Real => "Approximate number",
        TypeFamily.Boolean => "Yes or no",
        TypeFamily.Date => "Date",
        TypeFamily.Time => "Time of day",
        TypeFamily.Timestamp => "Date and time",
        TypeFamily.Instant => "Date and time with time zone",
        TypeFamily.Binary => "Files, images and other bytes",
        TypeFamily.Identifier => "Unique identifier",
        TypeFamily.Json => "JSON document",
        _ => string.Empty,
    };
}
