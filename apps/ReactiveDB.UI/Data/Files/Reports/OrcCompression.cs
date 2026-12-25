// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Finds the compression method of an ORC file, which its postscript holds.</summary>
internal static class OrcCompression
{
    /// <summary>Longest postscript, whose length is one byte.</summary>
    private const int MaximumPostscript = byte.MaxValue;

    /// <summary>Compression methods by number.</summary>
    private static readonly string[] Methods = ["None", "Zlib", "Snappy", "LZO", "LZ4", "Zstandard"];

    /// <summary>Reads the postscript.</summary>
    /// <param name="stream">Seekable file.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Name of the method.</returns>
    /// <exception cref="InvalidDataException">The file is damaged.</exception>
    internal static async Task<string> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var tail = new byte[(int)Math.Min(stream.Length, MaximumPostscript + 1)];
        stream.Position = stream.Length - tail.Length;
        await stream.ReadExactlyAsync(tail, cancellationToken).ConfigureAwait(false);
        return tail is [.., var length] && length < tail.Length
            ? Name(Method(tail.AsSpan(tail.Length - 1 - length, length)))
            : throw new InvalidDataException("The ORC postscript is damaged.");
    }

    /// <summary>Finds the number of the method.</summary>
    /// <param name="postscript">Message.</param>
    /// <returns>The number. A file without one is not compressed.</returns>
    private static ulong Method(ReadOnlySpan<byte> postscript)
    {
        const int methodField = 2;
        var method = 0UL;
        for (var reader = new ProtobufReader(postscript); reader.Read();)
        {
            method = reader.Field == methodField ? reader.Number : method;
        }

        return method;
    }

    /// <summary>Names a method.</summary>
    /// <param name="method">Number.</param>
    /// <returns>The name.</returns>
    private static string Name(ulong method) => method < (ulong)Methods.Length ? Methods[method] : $"Method {method}";
}
