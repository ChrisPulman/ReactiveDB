// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Persists bundled extension domains independently of session function activation.</summary>
internal static class SqlExtensionStorage
{
    /// <summary>Reserved identity property outside the SQL identifier alphabet.</summary>
    internal const string Tag = "\u0000extension";

    /// <summary>Static codec for geometry values, shared by casts, checkpoints and journal replay.</summary>
    internal static readonly Codec Geometry = new(
        "spatial.geometry",
        1,
        "GEOMETRY",
        static value => value switch
        {
            ManagedGeometry geometry => geometry,
            string text => WktGeometry.Parse(text, CancellationToken.None),
            SqlUnavailableValue unavailable when !SqlExtensionTypes.IsName(unavailable.CodecName) => unavailable,
            _ => null,
        },
        static value => WkbGeometry.Write((ManagedGeometry)value, true, CancellationToken.None),
        static bytes => WkbGeometry.Parse(bytes, CancellationToken.None));

    /// <summary>Codec revision field.</summary>
    private const string Revision = "version";

    /// <summary>Encoded value field.</summary>
    private const string Payload = "payload";

    /// <summary>Writes a self-identifying scalar in a nested or top-level cell.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="codec">Registration for the immutable carrier.</param>
    /// <param name="value">Validated value.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Write(Utf8JsonWriter writer, Codec codec, object value) =>
        WriteEnvelope(writer, codec.Identity, codec.Version, codec.Encode(value));

    /// <summary>Writes the stored bytes of an application value or of a value whose codec is unavailable.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Cell value.</param>
    /// <returns>Whether the value uses an extension envelope.</returns>
    internal static bool TryWrite(Utf8JsonWriter writer, object? value)
    {
        if (value is ExtensionValue extension)
        {
            WriteEnvelope(writer, extension.CodecName, extension.Version, extension.Payload);
            return true;
        }

        if (value is SqlUnavailableValue missing)
        {
            WriteEnvelope(writer, missing.CodecName, missing.Version!.Value, missing.Payload.Bytes);
            return true;
        }

        return false;
    }

    /// <summary>Restores a value, or keeps its bytes when its codec is missing or older.</summary>
    /// <param name="cell">Complete envelope.</param>
    /// <returns>The immutable managed value or an unavailable value.</returns>
    /// <exception cref="InvalidDataException">Malformed envelope or payload.</exception>
    internal static object Read(JsonElement cell)
    {
        ValidateFields(cell);
        var (identity, version) = ReadIdentity(cell.GetProperty(Tag), cell.GetProperty(Revision));
        var payload = cell.GetProperty(Payload);
        if (payload.ValueKind != JsonValueKind.String || !payload.TryGetBytesFromBase64(out var bytes))
        {
            throw new InvalidDataException("Invalid extension payload encoding.");
        }

        if (identity != Geometry.Identity)
        {
            return SqlExtensionTypes.Restore(identity, version, bytes);
        }

        if (version > Geometry.Version)
        {
            return new SqlUnavailableValue(identity, version, new(bytes), Geometry.Version);
        }

        try
        {
            return Geometry.Decode(bytes);
        }
        catch (FormatException error)
        {
            throw new InvalidDataException("Invalid extension payload.", error);
        }
    }

    /// <summary>Writes the shared envelope.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="identity">Stable domain identifier.</param>
    /// <param name="version">Payload revision.</param>
    /// <param name="payload">Encoded value.</param>
    private static void WriteEnvelope(Utf8JsonWriter writer, string identity, int version, ReadOnlySpan<byte> payload)
    {
        writer.WriteStartObject();
        writer.WriteString(Tag, identity);
        writer.WriteNumber(Revision, version);
        writer.WriteBase64String(Payload, payload);
        writer.WriteEndObject();
    }

    /// <summary>Rejects missing, repeated or additional fields before decoding any payload.</summary>
    /// <param name="cell">Extension envelope.</param>
    /// <exception cref="InvalidDataException">The envelope does not have the expected shape.</exception>
    private static void ValidateFields(JsonElement cell)
    {
        const int expected = 3;
        if (cell.ValueKind != JsonValueKind.Object || !cell.TryGetProperty(Tag, out _)
            || !cell.TryGetProperty(Revision, out _) || !cell.TryGetProperty(Payload, out _))
        {
            throw new InvalidDataException("Incomplete extension envelope.");
        }

        var count = 0;
        foreach (var property in cell.EnumerateObject())
        {
            count++;
        }

        if (count != expected)
        {
            throw new InvalidDataException("Unexpected extension envelope fields.");
        }
    }

    /// <summary>Validates the codec name and version before interpreting any bytes.</summary>
    /// <param name="identity">Stable domain identifier.</param>
    /// <param name="version">Stored codec revision.</param>
    /// <returns>Codec name and positive version.</returns>
    /// <exception cref="InvalidDataException">The name is empty or the version is not a positive integer.</exception>
    private static (string Identity, int Version) ReadIdentity(JsonElement identity, JsonElement version)
    {
        if (identity.ValueKind != JsonValueKind.String || identity.ValueEquals(string.Empty)
            || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var revision) || revision < 1)
        {
            throw new InvalidDataException("Invalid extension codec name or version.");
        }

        return (identity.GetString()!, revision);
    }

    /// <summary>Managed extension registration with a stable storage identity.</summary>
    /// <param name="Identity">Ordinal domain name.</param>
    /// <param name="Version">Binary format revision.</param>
    /// <param name="Name">SQL type name.</param>
    /// <param name="Convert">SQL assignment conversion.</param>
    /// <param name="Encode">Canonical storage encoder.</param>
    /// <param name="Decode">Validating storage decoder.</param>
    internal sealed record Codec(string Identity, int Version, string Name, Func<object, object?> Convert, Func<object, byte[]> Encode, Func<byte[], object> Decode);
}
