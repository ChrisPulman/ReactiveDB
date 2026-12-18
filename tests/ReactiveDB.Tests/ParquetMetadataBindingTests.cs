// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks shared metadata source boundaries.</summary>
public sealed class ParquetMetadataBindingTests
{
    /// <summary>Rejects spoofed sources in each metadata API.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsSources()
    {
        await using var stream = new MemoryStream();
        foreach (var function in new[] { "parquet_schema", "parquet_kv_metadata" })
        {
            foreach (var sql in new[]
            {
                $"SELECT 1 FROM other -- {function}('input')",
                $"SELECT 1 FROM other /* {function}('input') */",
                $"SELECT {function}('input') FROM other",
                $"SELECT 1 FROM {function}('input') UNION ALL SELECT 1 FROM other",
                $"SELECT 1 FROM {function}('input') UNION ALL SELECT 1 FROM read_parquet('input')",
                $"SELECT 1 FROM {function}('input') JOIN parquet_metadata('input') ON true",
                "SELECT 1 FROM read_parquet('input')",
                "SELECT 1",
            })
            {
                await Assert.That(() => Parquet.QuerySchemaAsync(stream, sql, default)).Throws<FormatException>();
                await Assert.That(() => Parquet.QueryKeyValueMetadataAsync(stream, sql, default)).Throws<FormatException>();
            }
        }

        await Assert.That(() => Parquet.QuerySchemaAsync(stream, "SELECT * FROM parquet_schema('input') a JOIN parquet_schema('input') b ON true", default)).Throws<FormatException>();
        await Assert.That(() => Parquet.QueryKeyValueMetadataAsync(
            stream,
            "SELECT * FROM parquet_kv_metadata('input') a JOIN parquet_kv_metadata('input') b ON true",
            default)).Throws<FormatException>();
        await Assert.That(() => Parquet.QueryParquetAsync(stream, "SELECT * FROM parquet_schema('input')", default)).Throws<FormatException>();
        await Assert.That(() => Parquet.QueryParquetAsync(stream, "SELECT * FROM parquet_kv_metadata('input')", default)).Throws<FormatException>();
    }
}
