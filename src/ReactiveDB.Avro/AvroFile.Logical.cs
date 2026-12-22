// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Compiles optional Avro logical conversions once per schema.</summary>
public static partial class AvroFile
{
    /// <summary>Resolves recognized annotations on primitive and fixed definitions.</summary>
    /// <param name="schema">Schema definition or primitive name.</param>
    /// <param name="kind">Physical type.</param>
    /// <param name="size">Fixed width, or zero for primitives.</param>
    /// <returns>Conversion pair, or null to retain the underlying Avro representation.</returns>
    private static Logical? BindLogical(JsonElement schema, string kind, int size)
    {
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("logicalType", out var annotation) || annotation.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var name = annotation.GetString()!;
        return name switch
        {
            "uuid" => UuidLogical(kind, size),
            "duration" => DurationLogical(kind, size),
            "decimal" => DecimalLogical(schema, kind, size),
            "big-decimal" => BigDecimalLogical(kind),
            _ => CalendarLogical(name, kind) ?? TimestampLogical(name, kind),
        };
    }

    /// <summary>Provides the conversions for one logical schema definition.</summary>
    /// <param name="Decode">Converts the physical datum to the logical value.</param>
    /// <param name="Encode">Validates and encodes the logical value.</param>
    private sealed record Logical(Func<Stream, CancellationToken, object> Decode, Func<object?, object> Encode);
}
