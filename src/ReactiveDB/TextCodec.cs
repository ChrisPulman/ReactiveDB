// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ZstdSharp;
using ZstdSharp.Unsafe;

namespace ReactiveDB;

/// <summary>Creates managed Zstandard wrappers while preserving caller stream ownership.</summary>
internal static class TextCodec
{
    /// <summary>Maximum decoder window logarithm, limiting history storage to 64 MiB.</summary>
    private const int MaximumWindowLog = 26;

    /// <summary>Enables the Zstandard frame content checksum.</summary>
    private const int ChecksumEnabled = 1;

    /// <summary>Creates a decoder that rejects unfinished frames at end of input.</summary>
    /// <param name="stream">Caller-owned compressed source.</param>
    /// <returns>An independently disposable decoder leaving the source open.</returns>
    internal static Stream ZstandardDecoder(Stream stream)
    {
        var decoder = new DecompressionStream(stream);
        decoder.SetParameter(ZSTD_dParameter.ZSTD_d_windowLogMax, MaximumWindowLog);
        return decoder;
    }

    /// <summary>Creates an encoder emitting checksummed frames on final disposal.</summary>
    /// <param name="stream">Caller-owned compressed destination.</param>
    /// <returns>An independently disposable encoder leaving the destination open.</returns>
    internal static Stream ZstandardEncoder(Stream stream)
    {
        var encoder = new CompressionStream(stream);
        encoder.SetParameter(ZSTD_cParameter.ZSTD_c_checksumFlag, ChecksumEnabled);
        return encoder;
    }
}
