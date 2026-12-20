// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL resource accounting after group and field selection.</summary>
public sealed class ParquetSqlLimitTests
{
    /// <summary>Exact integer bounds exclude the first row group, while residual predicates require both.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ChargesRetainedGroupsBeforeResidualFiltering()
    {
        const int expected = 42;
        const string equality = "SELECT x FROM read_parquet('input') WHERE x = 42";
        const string fallback = "SELECT x FROM read_parquet('input') WHERE (x = 42)";
        const string both = "SELECT x FROM read_parquet('input') WHERE x > 0";
        await using var input = ParquetPruningTests.CreateExactFixture();
        var limits = new ParquetReadLimits(input.Length, 1, 1, sizeof(int));
        var row = await input.QueryParquetAsync(equality, limits, default).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo(expected);
        await Assert.That(async () => await input.QueryParquetAsync(both, limits, default).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(async () => await Parquet.QueryParquetAsync(input, fallback, limits, default).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Only selected leaves count against the physical value budget.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ChargesSelectedLeaves()
    {
        const string oneLeaf = "SELECT g.x AS reading FROM parquet_scan('input')";
        const string bothLeaves = "SELECT g.x, g.y FROM parquet_scan('input')";
        ParquetField[] fields = [ParquetField.Struct("g", [ParquetField.Scalar("x", typeof(int)), ParquetField.Scalar("y", typeof(string))])];
        var value = new Dictionary<string, object?> { ["x"] = 1, ["y"] = "payload" };
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["g"] = value }];
        await using var input = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, input, default);
        var limits = new ParquetReadLimits(input.Length, 1, 1, long.MaxValue);
        var row = await Parquet.QueryParquetAsync(input, oneLeaf, limits, default).SingleAsync();
        await Assert.That(row["reading"]).IsEqualTo(1);
        var smallPage = new ParquetReadLimits(input.Length, 1, 1, 1);
        await Assert.That(async () => await input.QueryParquetAsync(oneLeaf, smallPage, default).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(async () => await input.QueryParquetAsync(bothLeaves, limits, default).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Metadata and data queries check file size before reading the footer.</summary>
    /// <param name="sql">Query over the caller-owned stream.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT * FROM parquet_file_metadata('input')")]
    [Arguments("SELECT * FROM parquet_metadata('input')")]
    [Arguments("SELECT * FROM read_parquet('input')")]
    public async Task RejectsOversizedFile(string sql)
    {
        await using var input = ParquetPruningTests.CreateExactFixture();
        input.Position = 0;
        var limits = new ParquetReadLimits(input.Length - 1, long.MaxValue, long.MaxValue, long.MaxValue);
        await Assert.That(async () => await input.QueryParquetAsync(sql, limits, default).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(input.Position).IsEqualTo(0L);
    }

    /// <summary>Binding and execution share one validated footer until enumeration finishes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadsFooterOncePerEnumeration()
    {
        const string sql = "SELECT x FROM read_parquet('input') WHERE x = 42";
        await using var file = ParquetPruningTests.CreateExactFixture();
        await using var input = new FooterCounter();
        file.Position = 0;
        await file.CopyToAsync(input);
        var query = input.QueryParquetAsync(sql, new(input.Length, 1, 1, sizeof(int)), CancellationToken.None);
        _ = await query.SingleAsync();
        await Assert.That(input.Reads).IsEqualTo(1);
        _ = await query.SingleAsync();
        const int enumerations = 2;
        await Assert.That(input.Reads).IsEqualTo(enumerations);
    }

    /// <summary>Counts reads of the fixed length and magic trailer.</summary>
    private sealed class FooterCounter : MemoryStream
    {
        /// <summary>Gets the number of trailer reads.</summary>
        internal int Reads { get; private set; }

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position == Length - sizeof(long))
            {
                Reads++;
            }

            return base.ReadAsync(buffer, cancellationToken);
        }
    }
}
