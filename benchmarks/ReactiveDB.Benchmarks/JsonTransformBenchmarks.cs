// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares constant and row-provided JSON transformation schemas.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("JSON transformations over 1024 rows")]
public class JsonTransformBenchmarks
{
    /// <summary>Query using a literal structure.</summary>
    private const string ConstantQuery = "SELECT to_json(from_json(payload, '{\"a\":[\"INTEGER\"]}')) AS value FROM inputs";

    /// <summary>Query using the structure stored with each payload.</summary>
    private const string ColumnQuery = "SELECT to_json(from_json(payload, schema_text)) AS value FROM inputs";

    /// <summary>Database holding the input rows.</summary>
    private Database _database = null!;

    /// <summary>Creates the input rows and checks both transformations.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A query produced unexpected values.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE inputs (payload VARCHAR, schema_text VARCHAR)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO inputs SELECT '{\"a\":[1,2]}', '{\"a\":[\"INTEGER\"]}' FROM range(1024)",
            CancellationToken.None);

        var constant = await ConstantSchema();
        var column = await ColumnSchema();
        Validate(constant);
        Validate(column);
    }

    /// <summary>Transforms each payload with a constant schema.</summary>
    /// <returns>Materialized rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> ConstantSchema() =>
        _database.Current.QuerySql(ConstantQuery, CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Transforms each payload with the equivalent schema from its row.</summary>
    /// <returns>Materialized rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> ColumnSchema() =>
        _database.Current.QuerySql(ColumnQuery, CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Checks every projected document.</summary>
    /// <param name="rows">Actual rows.</param>
    /// <exception cref="InvalidOperationException">A result is missing or incorrect.</exception>
    private static void Validate(IReadOnlyDictionary<string, object?>[] rows)
    {
        if (rows.Length != 1024)
        {
            throw new InvalidOperationException("Incorrect transformation row count.");
        }

        foreach (var row in rows)
        {
            if (!Equals(row["value"], "{\"a\":[1,2]}"))
            {
                throw new InvalidOperationException("Incorrect transformation result.");
            }
        }
    }
}
