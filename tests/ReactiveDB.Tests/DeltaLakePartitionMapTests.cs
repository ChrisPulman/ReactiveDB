// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises partition value maps in Delta Lake add actions.</summary>
public sealed class DeltaLakePartitionMapTests
{
    /// <summary>Partitioned metadata with a single string column.</summary>
    private const string Metadata = """{"metaData":{"format":{"provider":"parquet"},"schemaString":"{\"type\":\"struct\",\"fields\":[{\"name\":\"p\",\"type\":\"string\",\"nullable\":true,\"metadata\":{}}]}","partitionColumns":["p"],"configuration":{}}}""" + "\n";

    /// <summary>Rejects missing, malformed, and mismatched partition value maps.</summary>
    /// <param name="add">An add action containing an invalid map.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("""{"add":{"path":"x.parquet"}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":null}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":[]}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{}}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{"unknown":"v"}}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{"p":"v","extra":"v"}}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{"P":"v"}}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{"p":"v","p":"w"}}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{"p":1}}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{"p":true}}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{"p":{}}}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{"p":[]}}}""")]
    public async Task Replay_InvalidPartitionMap_ThrowsFormatException(string add) =>
        await Assert.That(async () => await DeltaLakeFixture.ReplayAsync(Metadata + add)).Throws<FormatException>();

    /// <summary>Accepts string and null partition values for the declared column.</summary>
    /// <param name="add">An add action containing a valid map.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{"p":"v"}}}""")]
    [Arguments("""{"add":{"path":"x.parquet","partitionValues":{"p":null}}}""")]
    public async Task Replay_ValidPartitionMap_AddsFile(string add)
    {
        var snapshot = await DeltaLakeFixture.ReplayAsync(Metadata + add);
        await Assert.That(snapshot.ActiveFiles[0]).IsEqualTo("x.parquet");
    }
}
