// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Recognizes compressed data files by the last part of their names, such as <c>.csv.gz</c>.</summary>
internal static class FileCompression
{
    /// <summary>Compression methods by extension.</summary>
    private static readonly Dictionary<string, QueryCompression> Methods = new(StringComparer.OrdinalIgnoreCase)
    {
        [".gz"] = QueryCompression.GZip,
        [".zst"] = QueryCompression.Zstandard,
        [".zstd"] = QueryCompression.Zstandard,
        [".br"] = QueryCompression.Brotli,
        [".zz"] = QueryCompression.ZLib,
    };

    /// <summary>Gets the extensions of compressed files.</summary>
    internal static IReadOnlyCollection<string> Extensions => Methods.Keys;

    /// <summary>Gets the compression of a file.</summary>
    /// <param name="path">File path.</param>
    /// <returns>The method, or null for an ordinary file.</returns>
    internal static QueryCompression? Method(string path) => Methods.TryGetValue(Path.GetExtension(path), out var method) ? method : null;

    /// <summary>Gets the extension of the data inside a compressed file.</summary>
    /// <param name="path">File path.</param>
    /// <returns>The extension that names the data format.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string DataExtension(string path) => Path.GetExtension(Method(path) is null ? path : Path.GetFileNameWithoutExtension(path));

    /// <summary>Gets the name of a file without the extensions of its format and compression.</summary>
    /// <param name="path">File path.</param>
    /// <returns>The plain name.</returns>
    internal static string Stem(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return Method(path) is null ? name : Path.GetFileNameWithoutExtension(name);
    }

    /// <summary>Reports whether SQL file functions read a file in place.</summary>
    /// <param name="path">File path.</param>
    /// <returns>Whether its compression is supported there.</returns>
    internal static bool IsReadInPlace(string path) => Method(path) is null or QueryCompression.GZip or QueryCompression.Zstandard;

    /// <summary>Opens a file and removes its compression.</summary>
    /// <param name="path">File path.</param>
    /// <returns>The owned stream of plain data.</returns>
    /// <exception cref="NotSupportedException">The compression can only be read by SQL file functions.</exception>
    internal static Stream Open(string path)
    {
        var method = Method(path);
#if !NET11_0_OR_GREATER
        if (method is QueryCompression.Zstandard)
        {
            throw new NotSupportedException($"'{Path.GetFileName(path)}' can only be read when it holds UTF-8 text. Decompress it first.");
        }
#endif

        var stream = TableFiles.OpenShared(path);
        Stream? plain = method switch
        {
#if NET11_0_OR_GREATER
            QueryCompression.Zstandard => new ZstandardStream(stream, CompressionMode.Decompress),
#endif
            QueryCompression.GZip => new GZipStream(stream, CompressionMode.Decompress),
            QueryCompression.Brotli => new BrotliStream(stream, CompressionMode.Decompress),
            QueryCompression.ZLib => new ZLibStream(stream, CompressionMode.Decompress),
            _ => null,
        };
        return plain is null ? stream : new LimitedStream(plain, path);
    }

    /// <summary>Finds the file below its decompression, because only its position tells how much is left.</summary>
    /// <param name="stream">Stream that <see cref="Open"/> returned.</param>
    /// <returns>File.</returns>
    internal static Stream Inner(Stream stream) => stream switch
    {
        LimitedStream limited => Inner(limited.Source),
        GZipStream gzip => gzip.BaseStream,
        BrotliStream brotli => brotli.BaseStream,
        ZLibStream zlib => zlib.BaseStream,
#if NET11_0_OR_GREATER
        ZstandardStream zstandard => zstandard.BaseStream,
#endif
        _ => stream,
    };
}
