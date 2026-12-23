// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures repeated SQL function-signature catalog scans and individual signature lookup.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL function signature catalog")]
public class SignatureBenchmarks
{
    /// <summary>SQL signature metadata.</summary>
    private const string CatalogFunctionName = "function_name";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogReturnType = "return_type";

    /// <summary>Snapshot reused across catalog queries.</summary>
    private DatabaseSnapshot _snapshot = null!;

    /// <summary>Initializes the catalog and verifies full scans and targeted signature lookup.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Catalog contents or repeated scans differ.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _snapshot = new Database().Current;
        var first = await CatalogScan();
        var second = await CatalogScan();
        var lookup = await IndividualLookup();
        if (first.Length == 0 || second.Length != first.Length || lookup.Length != 1
            || !Equals(lookup[0][CatalogFunctionName], "current_setting") || !Equals(lookup[0][CatalogReturnType], "VARCHAR"))
        {
            throw new InvalidOperationException("Unexpected SQL signature catalog results.");
        }

        for (var index = 0; index < first.Length; index++)
        {
            if (!Equals(first[index][CatalogFunctionName], second[index][CatalogFunctionName])
                || !Equals(first[index][CatalogReturnType], second[index][CatalogReturnType]))
            {
                throw new InvalidOperationException("Repeated SQL signature scans differ.");
            }
        }
    }

    /// <summary>Materializes all function names and declared result types on each invocation.</summary>
    /// <returns>Catalog signature rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> CatalogScan() =>
        _snapshot.QuerySql("SELECT function_name, return_type FROM reactivedb_functions() ORDER BY function_oid", CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes the signature of one known scalar function.</summary>
    /// <returns>The matching signature row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> IndividualLookup() =>
        _snapshot.QuerySql(
            "SELECT function_name, return_type FROM reactivedb_functions() WHERE function_name = 'current_setting'",
            CancellationToken.None).ToArrayAsync();
}
