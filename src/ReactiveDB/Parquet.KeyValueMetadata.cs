// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads file key/value metadata without decoding pages.</summary>
public static partial class Parquet
{
    /// <summary>Reads ordered key/value entries, preserving duplicate keys, binary values and absent values.</summary>
    /// <param name="source">The readable seekable stream, which remains open.</param>
    /// <param name="cancellationToken">Cancels footer reading.</param>
    /// <returns>Entries in footer order; a null value denotes an absent value and an empty array denotes a present empty value.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The source cannot be read or sought.</exception>
    /// <exception cref="FormatException">The footer or key/value metadata is malformed.</exception>
    public static async Task<IReadOnlyList<KeyValuePair<string, byte[]?>>> ReadKeyValueMetadataAsync(Stream source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(source));
        }

        var (metadata, _) = await ReadFooterAsync(source, cancellationToken).ConfigureAwait(false);
        var result = new List<KeyValuePair<string, byte[]?>>();
        if (metadata.ContainsKey(ReadValue5))
        {
            foreach (var entry in ReadList(metadata, ReadValue5))
            {
                var fields = ReadStruct(entry);
                var key = ReadText(fields, 1);
                byte[]? value = null;
                if (fields.TryGetValue(ReadValue2, out var raw))
                {
                    value = raw as byte[] ?? throw new FormatException("Expected binary metadata value.");
                }

                result.Add(new(key, value));
            }
        }

        return result.AsReadOnly();
    }
}
