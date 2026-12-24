// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Compiles optional Avro logical conversions once per schema.</summary>
public static partial class AvroFile
{
    /// <summary>Shared physical decoder for integer-backed logical annotations.</summary>
    private static readonly Func<Stream, CancellationToken, int> ReadInt32 = Integer;

    /// <summary>Shared physical decoder for long-backed logical annotations.</summary>
    private static readonly Func<Stream, CancellationToken, long> ReadInt64 = Long;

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

    /// <summary>Shares conversion logic between direct stream reads and materialized reader values.</summary>
    /// <typeparam name="T">Physical representation.</typeparam>
    /// <param name="read">Typed physical decoder.</param>
    /// <param name="convert">Logical conversion.</param>
    /// <param name="encode">Physical writer conversion.</param>
    /// <returns>A codec with a direct path that avoids boxing intermediate numeric values.</returns>
    private static Logical CodecFor<T>(Func<Stream, CancellationToken, T> read, Func<T, object> convert, Func<object?, object> encode) =>
        new((source, token) => convert(read(source, token)), encode, value => convert((T)value));

    /// <summary>Retains valid decimal parameters without enabling writer-side logical decoding.</summary>
    /// <param name="node">Primitive or fixed schema node.</param>
    /// <param name="schema">Physical schema declaration.</param>
    /// <returns>Precision and scale when a valid decimal annotation is present.</returns>
    private static (int Precision, int Scale)? DecimalShape(Node node, JsonElement schema) =>
        node.Kind is "bytes" or "fixed" && schema.ValueKind == JsonValueKind.Object
            && schema.TryGetProperty("logicalType", out var type) && type.ValueKind == JsonValueKind.String && type.ValueEquals("decimal")
            ? DecimalParameters(schema, node.Kind, node.Size)
            : null;

    /// <summary>Provides the conversions for one logical schema definition.</summary>
    /// <param name="Decode">Converts the physical datum to the logical value.</param>
    /// <param name="Encode">Validates and encodes the logical value.</param>
    /// <param name="ConvertValue">Converts a promoted value or a materialized default.</param>
    private sealed record Logical(Func<Stream, CancellationToken, object> Decode, Func<object?, object> Encode, Func<object, object> ConvertValue);
}
