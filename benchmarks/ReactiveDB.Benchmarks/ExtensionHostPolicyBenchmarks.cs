// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures steady-state host policy checks and reservation allocations.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Extension host policy: 1024 bytes, one work slot")]
public class ExtensionHostPolicyBenchmarks
{
    /// <summary>Memory reserved by one operation.</summary>
    private const long ReservationBytes = 1024;

    /// <summary>Explicit capability declaration reused between operations.</summary>
    private readonly string[] _required = ["read"];

    /// <summary>Reusable host scope independent of measured setup.</summary>
    private readonly ExtensionHostPolicy _policy = new(["read"], new Dictionary<string, string> { ["mode"] = "read" }, ReservationBytes, 1);

    /// <summary>Reserves and releases one steady-state memory and concurrency lease.</summary>
    /// <returns>Accounting observed while the lease is held.</returns>
    [Benchmark]
    public (long MemoryBytes, int Concurrency) ReserveDispose()
    {
        using var lease = _policy.Budget.Reserve(ReservationBytes);
        return _policy.Budget.Usage;
    }

    /// <summary>Checks a permitted capability and executes a scoped activation callback.</summary>
    /// <returns>Materialized callback result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string PermittedActivation() => _policy.Activate(_required, ReservationBytes, static configuration => configuration["mode"]);
}
