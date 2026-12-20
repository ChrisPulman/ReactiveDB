// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent Parquet read limits and validation before enumeration.</summary>
public sealed class ParquetReadLimitsTests
{
    /// <summary>All four limits retain their full precision beyond the signed 32-bit range.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreservesLimits()
    {
        const long rows = (long)int.MaxValue + 1;
        const long values = rows + 1;
        const long decoded = long.MaxValue - 1;
        var limits = new ParquetReadLimits(long.MaxValue, rows, values, decoded);
        await Assert.That(limits.MaxFileBytes).IsEqualTo(long.MaxValue);
        await Assert.That(limits.MaxRows).IsEqualTo(rows);
        await Assert.That(limits.MaxValues).IsEqualTo(values);
        await Assert.That(limits.MaxDecodedBytes).IsEqualTo(decoded);
    }

    /// <summary>Each limit rejects zero and negative values independently.</summary>
    /// <param name="limit">Invalid budget.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    public async Task RejectsNonpositiveLimits(long limit)
    {
        await Assert.That(() => new ParquetReadLimits(limit, 1, 1, 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ParquetReadLimits(1, limit, 1, 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ParquetReadLimits(1, 1, limit, 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ParquetReadLimits(1, 1, 1, limit)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Bounded readers reject missing limits before returning a sequence.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingLimits()
    {
        const string sql = "SELECT * FROM read_parquet('input')";
        var projection = new Dictionary<string, int> { ["sensor"] = 1 };
        await Assert.That(static () => Parquet.ReadAsync(Stream.Null, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => Parquet.ReadByFieldIdAsync(Stream.Null, projection, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.QueryParquetAsync(Stream.Null, sql, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => Stream.Null.QueryParquetAsync(sql, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }
}
