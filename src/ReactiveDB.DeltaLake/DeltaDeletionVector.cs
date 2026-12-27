// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Location and size of the deletion vector of one data file.</summary>
/// <param name="Storage">Storage type: a relative file, inline text or an absolute path.</param>
/// <param name="Location">Encoded file identifier or inline bitmap.</param>
/// <param name="Offset">Offset inside the file, or null.</param>
/// <param name="Size">Serialized bitmap size.</param>
/// <param name="Cardinality">Number of deleted rows.</param>
internal sealed record DeltaDeletionVector(string Storage, string Location, int? Offset, int Size, long Cardinality)
{
    /// <summary>Encoded length of a file identifier.</summary>
    private const int EncodedIdentifier = 20;

    /// <summary>Largest padding of an inline bitmap.</summary>
    private const int MaximumPadding = 3;

    /// <summary>Gets the identity that forms the logical file key together with the data path.</summary>
    internal string Identity => Offset is { } offset ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Storage}{Location}@{offset}") : Storage + Location;

    /// <summary>Reads a descriptor from a file action.</summary>
    /// <param name="file">Add or remove action.</param>
    /// <returns>The descriptor, or null when every row is live.</returns>
    /// <exception cref="FormatException">The descriptor is malformed.</exception>
    internal static DeltaDeletionVector? Parse(JsonElement file)
    {
        if (!file.TryGetProperty("deletionVector", out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var size = Integer(value, "sizeInBytes");
        var cardinality = Integer(value, "cardinality");
        var offset = value.TryGetProperty("offset", out var start) && start.ValueKind != JsonValueKind.Null ? Integer(value, "offset") : (long?)null;
        if (size > int.MaxValue || offset > int.MaxValue)
        {
            throw new FormatException("The Delta deletion vector size or offset is too large.");
        }

        var storage = DeltaPartitionSchema.ReadString(DeltaPartitionSchema.ReadProperty(value, "storageType"));
        var location = DeltaPartitionSchema.ReadString(DeltaPartitionSchema.ReadProperty(value, "pathOrInlineDv"));
        return new(storage, location, (int?)offset, (int)size, cardinality);
    }

    /// <summary>Gets the escaped table path of a stored bitmap.</summary>
    /// <returns>The relative path, or null for an inline bitmap.</returns>
    /// <exception cref="FormatException">The path is malformed or escapes the table.</exception>
    /// <exception cref="NotSupportedException">The storage type is unsupported.</exception>
    internal string? ResolvePath()
    {
        switch (Storage)
        {
            case "i":
                return null;
            case "u" when Location.Length >= EncodedIdentifier:
            {
                var prefix = Location[..^EncodedIdentifier];
                var identifier = new Guid(DeltaBase85.Decode(Location.AsSpan(prefix.Length)), true);
                var path = $"{(prefix.Length == 0 ? prefix : $"{Uri.EscapeDataString(prefix)}/")}deletion_vector_{identifier:D}.bin";
                DeltaPath.Validate(path);
                return path;
            }

            case "u":
                throw new FormatException("The Delta deletion vector file identifier is too short.");
            case "p":
                throw new NotSupportedException("Delta deletion vectors with absolute paths are unsupported.");
            default:
                throw new NotSupportedException($"The Delta deletion vector storage type '{Storage}' is unsupported.");
        }
    }

    /// <summary>Loads and validates the bitmap.</summary>
    /// <param name="resolver">Opens relative table paths.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>A cursor over the deleted rows.</returns>
    /// <exception cref="FormatException">The bitmap is truncated, corrupt or inconsistent.</exception>
    /// <exception cref="NotSupportedException">The resolved stream is not seekable.</exception>
    internal async ValueTask<RawDeletionCursor> LoadAsync(Func<string, CancellationToken, ValueTask<Stream>> resolver, CancellationToken cancellationToken)
    {
        if (ResolvePath() is not { } path)
        {
            return new(DecodeInline());
        }

        await using var stream = await resolver(path, cancellationToken).ConfigureAwait(false);
        if (!stream.CanSeek)
        {
            throw new NotSupportedException("Delta deletion vectors require a seekable stream.");
        }

        var start = Offset ?? 0;
        if (start < 1 || stream.Length - start < (long)Size + RawDeletionBitmap.FrameOverhead)
        {
            throw new FormatException("The Delta deletion vector range is outside its file.");
        }

        stream.Position = 0;
        var version = new byte[1];
        await stream.ReadExactlyAsync(version, cancellationToken).ConfigureAwait(false);
        if (version[0] != 1)
        {
            throw new FormatException("The Delta deletion vector file version is unsupported.");
        }

        stream.Position = start;
        var frame = new byte[(long)Size + RawDeletionBitmap.FrameOverhead];
        await stream.ReadExactlyAsync(frame, cancellationToken).ConfigureAwait(false);
        return new(RawDeletionBitmap.ParseFrame(frame, Cardinality));
    }

    /// <summary>Reads a required nonnegative integer.</summary>
    /// <param name="value">The deletion vector descriptor.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The integer.</returns>
    /// <exception cref="FormatException">The property is missing, negative or not an integer.</exception>
    private static long Integer(JsonElement value, string name)
    {
        var property = DeltaPartitionSchema.ReadProperty(value, name);
        return property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out var number) && number >= 0
            ? number
            : throw new FormatException($"The Delta deletion vector requires a nonnegative integer {name}.");
    }

    /// <summary>Decodes a bitmap stored in the log.</summary>
    /// <returns>The validated bitmap.</returns>
    /// <exception cref="FormatException">The declared size differs from the text.</exception>
    private RawDeletionBitmap DecodeInline()
    {
        var data = DeltaBase85.Decode(Location);
        if (data.Length - Size is < 0 or > MaximumPadding)
        {
            throw new FormatException("The inline Delta deletion vector size differs from its declaration.");
        }

        return new(data[..Size], Cardinality);
    }
}
