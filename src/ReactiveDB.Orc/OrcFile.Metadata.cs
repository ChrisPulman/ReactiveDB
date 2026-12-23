// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Reads ORC file metadata without reading stripe payloads.</summary>
public static partial class OrcFile
{
    /// <summary>Reads the footer from a caller-owned seekable ORC stream.</summary>
    /// <param name="source">ORC input, left open.</param>
    /// <returns>The validated file metadata.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<OrcMetadata> ReadMetadataAsync(Stream source) => ReadMetadataAsync(source, CancellationToken.None);

    /// <summary>Reads the footer from a caller-owned seekable ORC stream with cancellation.</summary>
    /// <param name="source">ORC input, left open.</param>
    /// <param name="cancellationToken">Cancels file reads and metadata decoding.</param>
    /// <returns>The validated file metadata.</returns>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="NotSupportedException">The input is not seekable or uses an unsupported feature.</exception>
    /// <exception cref="FormatException">The ORC framing or metadata is malformed.</exception>
    public static Task<OrcMetadata> ReadMetadataAsync(Stream source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ReadMetadataCoreAsync(source, cancellationToken);
    }

    /// <summary>Loads the file directory without reading stripe payloads.</summary>
    /// <param name="source">Caller-owned input.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The validated file metadata.</returns>
    /// <exception cref="NotSupportedException">The input is not seekable.</exception>
    private static async Task<OrcMetadata> ReadMetadataCoreAsync(Stream source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!source.CanSeek)
        {
            throw new NotSupportedException("ORC input must be seekable.");
        }

        var (metadata, _) = await DirectoryAsync(source, cancellationToken).ConfigureAwait(false);
        return metadata;
    }
}
