// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks common ORC column statistics and physical preorder.</summary>
public sealed class OrcCommonStatsTests
{
    /// <summary>Number-of-values protobuf field.</summary>
    private const int CountField = 1;

    /// <summary>Has-null protobuf field.</summary>
    private const int HasNullField = 10;

    /// <summary>Bytes-on-disk protobuf field.</summary>
    private const int BytesField = 11;

    /// <summary>Repeated footer statistics protobuf field.</summary>
    private const int StatisticsField = 7;

    /// <summary>Sample nonzero value count.</summary>
    private const ulong ValueCount = 127;

    /// <summary>Sample on-disk byte count.</summary>
    private const ulong DiskBytes = 4096;

    /// <summary>No statistics are distinct from a present record whose fields are absent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AbsentAndEmptyStatistics()
    {
        var absent = OrcMetadataFixture.Read();
        await Assert.That(absent.Statistics.Count).IsEqualTo(0);
        var empty = OrcMetadataFixture.Read(stats: []);
        await Assert.That(empty.Statistics.Count).IsEqualTo(1);
        await Assert.That(empty.Statistics[0].NumberOfValues).IsNull();
        await Assert.That(empty.Statistics[0].HasNull).IsNull();
        await Assert.That(empty.Statistics[0].BytesOnDisk).IsNull();
    }

    /// <summary>Nonzero protobuf booleans are true, and unsigned counters retain their full range.</summary>
    /// <param name="wireValue">Wire value of the has-null field.</param>
    /// <param name="expected">Expected Boolean.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0UL, false)]
    [Arguments(1UL, true)]
    [Arguments(2UL, true)]
    [Arguments(ulong.MaxValue, true)]
    public async Task CommonFields(ulong wireValue, bool expected)
    {
        byte[] stats =
        [
            .. OrcMetadataFixture.Int(CountField, ulong.MaxValue),
            .. OrcMetadataFixture.Int(HasNullField, wireValue),
            .. OrcMetadataFixture.Int(BytesField, DiskBytes),
        ];
        var result = OrcMetadataFixture.Read(stats: stats).Statistics[0];
        await Assert.That(result.NumberOfValues).IsEqualTo((ulong?)ulong.MaxValue);
        await Assert.That(result.HasNull).IsEqualTo((bool?)expected);
        await Assert.That(result.BytesOnDisk).IsEqualTo((ulong?)DiskBytes);
    }

    /// <summary>Known common fields reject a length-delimited wire value.</summary>
    /// <param name="field">Common field number.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(CountField)]
    [Arguments(HasNullField)]
    [Arguments(BytesField)]
    public async Task IncorrectCommonWireType(int field)
    {
        var stats = OrcMetadataFixture.Blob(field, []);
        await Assert.That(() => OrcMetadataFixture.Read(stats: stats)).Throws<FormatException>();
    }

    /// <summary>Repeated footer statistics must be length-delimited messages.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncorrectStatisticsWireType()
    {
        var footer = OrcMetadataFixture.Int(StatisticsField, 1);
        await Assert.That(() => OrcMetadataFixture.Read(footer: footer)).Throws<FormatException>();
    }

    /// <summary>Repeated footer statistics retain physical order, including an empty first record.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedStatisticsRetainOrder()
    {
        byte[] second =
        [
            .. OrcMetadataFixture.Int(CountField, ValueCount),
            .. OrcMetadataFixture.Int(HasNullField, 1),
            .. OrcMetadataFixture.Int(BytesField, DiskBytes),
        ];
        byte[] footer = [.. OrcMetadataFixture.Blob(StatisticsField, []), .. OrcMetadataFixture.Blob(StatisticsField, second)];
        var result = OrcMetadataFixture.Read(footer: footer).Statistics;
        const int expectedCount = 2;
        await Assert.That(result.Count).IsEqualTo(expectedCount);
        await Assert.That(result[0].NumberOfValues).IsNull();
        await Assert.That(result[0].HasNull).IsNull();
        await Assert.That(result[0].BytesOnDisk).IsNull();
        await Assert.That(result[1].NumberOfValues).IsEqualTo((ulong?)ValueCount);
        await Assert.That(result[1].HasNull == true).IsTrue();
        await Assert.That(result[1].BytesOnDisk).IsEqualTo((ulong?)DiskBytes);
    }
}
