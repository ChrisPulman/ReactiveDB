// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures actual FILE inline checksum verification.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("{Algorithm}")]
public class ParquetFileChecksumBenchmarks
{
    /// <summary>Published file_reference inline bytes.</summary>
    private readonly byte[] _inline = "hello"u8.ToArray();

    /// <summary>Gets or sets the checksum algorithm.</summary>
    [Params("SHA-256", "CRC32", "CRC32C")]
    public string Algorithm { get; set; } = "SHA-256";

    /// <summary>Gets or sets the complete token.</summary>
    private string Token { get; set; } = string.Empty;

    /// <summary>Sets the published checksum independently of measurement.</summary>
    [GlobalSetup]
    public void Setup() => Token = Algorithm switch
    {
        "SHA-256" => "SHA-256:2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824",
        "CRC32" => "CRC32:3610a686",
        _ => "CRC32C:9a71bb4c",
    };

    /// <summary>Recomputes and materializes the verification outcome.</summary>
    /// <returns>Verification status as its numeric value.</returns>
    [Benchmark]
    public int Verify() => (int)ParquetFileChecksum.Verify(_inline, Token);
}
