// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates stripe descriptors for columns excluded by projection.</summary>
public sealed class OrcProjectionDescriptorTests
{
    /// <summary>Omitted in the fixture.</summary>
    private const string Omitted = "omitted";

    /// <summary>ORC struct type kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer type kind.</summary>
    private const int IntKind = 3;

    /// <summary>Column identifier for the projected value.</summary>
    private const int ValueColumn = 1;

    /// <summary>Column identifier for the omitted value.</summary>
    private const int OmittedColumn = 2;

    /// <summary>ORC data stream kind.</summary>
    private const int DataStream = 1;

    /// <summary>An unsupported column encoding kind.</summary>
    private const int InvalidEncoding = 4;

    /// <summary>Rejects duplicate stream descriptors on an omitted column.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsDuplicateStreamsOnOmittedColumn()
    {
        byte[] data = [0xff, 0x02];
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [ValueColumn, OmittedColumn], ["v", Omitted]), (IntKind, [], []), (IntKind, [], [])],
            [(ValueColumn, DataStream, data), (OmittedColumn, DataStream, data), (OmittedColumn, DataStream, data)],
            [(0, 0), (0, 0), (0, 0)]);
        await Assert.That(async () => { await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["v"] }, CancellationToken.None).ToArrayAsync(); }).Throws<FormatException>();
    }

    /// <summary>Rejects an invalid encoding descriptor on an omitted column.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsInvalidEncodingOnOmittedColumn()
    {
        byte[] data = [0xff, 0x02];
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [ValueColumn, OmittedColumn], ["v", Omitted]), (IntKind, [], []), (IntKind, [], [])],
            [(ValueColumn, DataStream, data), (OmittedColumn, DataStream, data)],
            [(0, 0), (0, 0), (InvalidEncoding, 0)]);
        await Assert.That(async () => { await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["v"] }, CancellationToken.None).ToArrayAsync(); }).Throws<FormatException>();
    }

    /// <summary>Rejects an omitted data stream crossing the index region boundary.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsOmittedStreamCrossingRegionBoundary()
    {
        byte[] data = [0xff, 0x02];
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [ValueColumn, OmittedColumn], ["v", Omitted]), (IntKind, [], []), (IntKind, [], [])],
            [(OmittedColumn, DataStream, data), (ValueColumn, DataStream, data)],
            [(0, 0), (0, 0), (0, 0)],
            indexLength: 1);
        await Assert.That(async () => { await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["v"] }, CancellationToken.None).ToArrayAsync(); }).Throws<FormatException>();
    }
}
