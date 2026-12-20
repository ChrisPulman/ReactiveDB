// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Versioned packed bit cell codec.</summary>
internal static class SqlBitStorage
{
    /// <summary>Numeric tag distinguishes packed bits from struct fields.</summary>
    internal const string Tag = "$bit";

    /// <summary>Current packed representation version.</summary>
    private const int Version = 1;

    /// <summary>Writes a packed cell.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Logical bits.</param>
    internal static void Write(Utf8JsonWriter writer, BitString value)
    {
        writer.WriteStartObject();
        writer.WriteNumber(Tag, Version);
        writer.WriteNumber("length", value.Length);
        writer.WriteBase64String("bytes", value.Bytes);
        writer.WriteEndObject();
    }

    /// <summary>Validates and decodes a tagged packed cell.</summary>
    /// <param name="cell">Stored cell.</param>
    /// <param name="version">Numeric version tag.</param>
    /// <returns>Validated immutable bits.</returns>
    /// <exception cref="InvalidDataException">The stored representation is malformed.</exception>
    internal static BitString Read(JsonElement cell, JsonElement version)
    {
        if (!version.TryGetInt32(out var codec) || codec != Version
            || !cell.TryGetProperty("length", out var lengthCell) || lengthCell.ValueKind != JsonValueKind.Number
            || !lengthCell.TryGetInt32(out var length) || length < 0
            || !cell.TryGetProperty("bytes", out var bytesCell) || bytesCell.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException("Invalid or unsupported packed bit cell encoding.");
        }

        try
        {
            return BitString.FromBytes(bytesCell.GetBytesFromBase64(), length);
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException("Invalid packed bit payload.", exception);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("Invalid packed bit payload.", exception);
        }
    }
}
