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
    internal static void Write(Utf8JsonWriter writer, Codec codec, object value)
    {
        writer.WriteStartObject();
        writer.WriteString(Tag, codec.Identity);
        writer.WriteNumber(Revision, codec.Version);
        writer.WriteBase64String(Payload, codec.Encode(value));
        writer.WriteEndObject();
    }

    /// <summary>Restores a value only when both its identity and version are supported.</summary>
    /// <param name="cell">Complete envelope.</param>
    /// <returns>The immutable managed value.</returns>
    /// <exception cref="InvalidDataException">Malformed or unsupported storage contract.</exception>
    internal static object Read(JsonElement cell)
    {
        ValidateFields(cell);
        var codec = Resolve(cell.GetProperty(Tag), cell.GetProperty(Revision));
        var payload = cell.GetProperty(Payload);
        if (payload.ValueKind != JsonValueKind.String || !payload.TryGetBytesFromBase64(out var bytes))
        {
            throw new InvalidDataException("Invalid extension payload encoding.");
        }

        try
        {
            return codec.Decode(bytes);
        }
        catch (FormatException error)
        {
            throw new InvalidDataException("Invalid extension payload.", error);
        }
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

    /// <summary>Matches the registered domain before interpreting its bytes.</summary>
    /// <param name="identity">Stable domain identifier.</param>
    /// <param name="version">Stored codec revision.</param>
    /// <returns>The matching statically rooted codec.</returns>
    /// <exception cref="InvalidDataException">No matching codec is available.</exception>
    private static Codec Resolve(JsonElement identity, JsonElement version)
    {
        if (identity.ValueKind != JsonValueKind.String || !identity.ValueEquals(Geometry.Identity)
            || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var revision) || revision != Geometry.Version)
        {
            throw new InvalidDataException("The stored extension domain or codec version is unavailable.");
        }

        return Geometry;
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
