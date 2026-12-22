#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB.Orc/ReactiveDB.Orc.csproj

using ReactiveDB;

const int vectorRows = 10_000;

const int nullableRows = 70_000;

const int missingCells = 220_000;

if (args.Length != 1)
{
    throw new ArgumentException("Supply the Apache ORC examples directory.");
}

var root = args[0];

var token = CancellationToken.None;

await VerifySnappyAsync(Path.Combine(root, "TestOrcFile.testSnappy.orc"), vectorRows, 0, token);

await VerifySnappyAsync(Path.Combine(root, "nulls-at-end-snappy.orc"), nullableRows, missingCells, token);

await using var lz4 = File.OpenRead(Path.Combine(root, "TestVectorOrcFile.testLz4.orc"));

await using var zstd = File.OpenRead(Path.Combine(root, "TestVectorOrcFile.testZstd.0.12.orc"));

await using var other = OrcFile.ReadAsync(zstd, token).GetAsyncEnumerator(token);

var rows = 0;

await foreach (var row in OrcFile.ReadAsync(lz4, token))
{
    if (!await other.MoveNextAsync() || row.Count != 3 || other.Current.Count != row.Count)
    {
        throw new InvalidDataException($"Unexpected vector dimensions at row {rows}.");
    }

    foreach (var pair in row)
    {
        if (!Equals(pair.Value, other.Current[pair.Key]))
        {
            throw new InvalidDataException($"Different value at row {rows} in column {pair.Key}.");
        }
    }

    rows++;
}

if (rows != vectorRows || await other.MoveNextAsync())
{
    throw new InvalidDataException("Unexpected vector row count.");
}

await Console.Out.WriteLineAsync($"Verified {rows} matching LZ4 and Zstandard rows.");

static async Task VerifySnappyAsync(string file, int expectedRows, int expectedNulls, CancellationToken token)
{
    await using var stream = File.OpenRead(file);
    var count = 0;
    var nulls = 0;
    await foreach (var row in OrcFile.ReadAsync(stream, token))
    {
        count++;
        foreach (var value in row.Values)
        {
            if (value is null)
            {
                nulls++;
            }
        }
    }

    if (count != expectedRows || nulls != expectedNulls)
    {
        throw new InvalidDataException($"Unexpected counts for {file}.");
    }

    await Console.Out.WriteLineAsync($"Verified {Path.GetFileName(file)} with {count} rows and {nulls} null cells.".AsMemory(), token);
}

// Compare projected pages against the complete decoder on the same external corpus.
foreach (var name in new[]
{
    "TestOrcFile.testSnappy.orc",
    "nulls-at-end-snappy.orc",
    "TestVectorOrcFile.testLz4.orc",
    "TestVectorOrcFile.testZstd.0.12.orc",
})
{
    await VerifyProjectedPagesAsync(Path.Combine(root, name), token);
}

static async Task VerifyProjectedPagesAsync(string file, CancellationToken token)
{
    string[] columns;
    await using (var schemaStream = File.OpenRead(file))
    {
        await using var first = OrcFile.ReadAsync(schemaStream, token).GetAsyncEnumerator(token);
        if (!await first.MoveNextAsync() || first.Current.Count == 0)
        {
            throw new InvalidDataException($"No columns found in {file}.");
        }

        using var keys = first.Current.Keys.GetEnumerator();
        _ = keys.MoveNext();
        columns = [keys.Current];
    }

    // Include empty pages, ordinary pages, row-group boundaries and the file tail.
    const int page = 100;
    const int start = 10;
    const int boundary = 65_530;
    foreach (var (offset, limit) in new[] { (0, 0), (start, page), (vectorRows - start, page), (boundary, page), (nullableRows - start, page), (nullableRows + start, page) })
    {
        await ComparePageAsync(file, columns, offset, limit, token);
    }

    await Console.Out.WriteLineAsync($"Verified projected pages for {Path.GetFileName(file)}.".AsMemory(), token);
}

static async Task ComparePageAsync(string file, string[] columns, int offset, int limit, CancellationToken token)
{
    await using var fullStream = File.OpenRead(file);
    await using var projectedStream = File.OpenRead(file);
    await using var projected = OrcFile.ReadAsync(
        projectedStream,
        new OrcReadOptions { Columns = columns, Offset = offset, Limit = limit },
        token).GetAsyncEnumerator(token);
    var index = 0;
    var compared = 0;
    await foreach (var fullRow in OrcFile.ReadAsync(fullStream, token))
    {
        if (compared >= limit)
        {
            break;
        }

        index++;
        if (index <= offset)
        {
            continue;
        }

        if (!await projected.MoveNextAsync() || projected.Current.Count != columns.Length)
        {
            throw new InvalidDataException($"Unexpected projected dimensions in {file} at row {index - 1}.");
        }

        foreach (var column in columns)
        {
            if (!projected.Current.TryGetValue(column, out var value)
                || !System.Collections.StructuralComparisons.StructuralEqualityComparer.Equals(fullRow[column], value))
            {
                throw new InvalidDataException($"Different projected value in {file} at row {index - 1}, column {column}.");
            }
        }

        compared++;
    }

    if (await projected.MoveNextAsync())
    {
        throw new InvalidDataException($"Unexpected extra projected rows in {file} for offset {offset}, limit {limit}.");
    }
}
