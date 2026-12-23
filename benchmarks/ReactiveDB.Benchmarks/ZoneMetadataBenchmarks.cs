// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares cached checkpoint framing validation with and without zone release metadata.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Checkpoint zone metadata validation")]
public class ZoneMetadataBenchmarks
{
    /// <summary>Sample catalog entries shared by both checkpoint versions.</summary>
    private const string Tables = """
        ["sensors","CREATE TABLE sensors (id INTEGER, name VARCHAR)",0,[[1,"temperature"],[2,"pressure"]]],
        ["readings","CREATE TABLE readings (id INTEGER, reading DOUBLE)",0,[[1,21.5],[2,101.25]]]
        """;

    /// <summary>Cached parsed checkpoint without zone metadata.</summary>
    private JsonDocument _checkpoint3 = null!;

    /// <summary>Cached parsed checkpoint containing zone metadata.</summary>
    private JsonDocument _checkpoint4 = null!;

    /// <summary>Parses both envelopes outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _checkpoint3 = JsonDocument.Parse($"[\"ReactiveDB/Checkpoint3\",0,\"00000000-0000-0000-0000-000000000001\",{Tables}]");
        _checkpoint4 = JsonDocument.Parse($"[\"ReactiveDB/Checkpoint4\",0,\"00000000-0000-0000-0000-000000000001\",\"2025b\",{Tables}]");
    }

    /// <summary>Disposes both cached parsed envelopes.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _checkpoint3.Dispose();
        _checkpoint4.Dispose();
    }

    /// <summary>Validates the prior checkpoint framing against a small sample catalog.</summary>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Checkpoint3() => RecoveryFraming.Validate(_checkpoint3.RootElement, false, CancellationToken.None);

    /// <summary>Validates checkpoint framing including the additional zone release string.</summary>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Checkpoint4() => RecoveryFraming.Validate(_checkpoint4.RootElement, false, CancellationToken.None);
}
