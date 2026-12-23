// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Scalar metadata for caller-defined nested schemas.</summary>
public static partial class ArrowIpc
{
    /// <summary>Creates scalar metadata matching the standard writer's physical representation.</summary>
    /// <param name="type">The exact CLR scalar type.</param>
    /// <returns>The nullable scalar field.</returns>
    /// <exception cref="ArgumentException">The scalar type is unsupported or needs decimal metadata.</exception>
    internal static ArrowIpcField NestedLeaf(Type type)
    {
        if (type == typeof(ArrowDecimalValue) || !WriteTypes.TryGetValue(type, out var descriptor))
        {
            throw new ArgumentException("Unsupported scalar type; use Decimal for explicit decimal metadata.", nameof(type));
        }

        var (kind, width, signed) = descriptor;
        var field = new ArrowIpcField(string.Empty, true, width, signed, kind == FloatingPointType);
        if (kind == IntervalType)
        {
            return field with { IntervalUnit = IntervalCode(width) };
        }

        if (kind == NullType)
        {
            return field with { IsNullType = true };
        }

        if (IsTemporalType(kind))
        {
            var metadata = TemporalMetadata(kind);
            var unit = (short)metadata[0];
            return field with
            {
                ByteWidth = TemporalWidth(kind, unit),
                TemporalKind = kind,
                Unit = unit,
                TimeZone = type == typeof(DateTimeOffset) ? "UTC" : null,
            };
        }

        return field;
    }
}
