// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical skipping of corrupt unselected nested streams.</summary>
public sealed class OrcFieldCorruptTests
{
    /// <summary>Struct column name.</summary>
    private const string Device = "device";

    /// <summary>Valid nested field value.</summary>
    private const int Expected = 7;

    /// <summary>Reads one struct child while bypassing corrupt data in its sibling.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UnselectedCorruptNestedStreamIsSkipped()
    {
        await using var stream = Create();
        var options = new OrcReadOptions { FieldPaths = [[Device, "good"]] };
        var row = await OrcFile.ReadAsync(stream, options, CancellationToken.None).SingleAsync();
        var device = (IReadOnlyDictionary<string, object?>)row[Device]!;
        await Assert.That(device.Count).IsEqualTo(1);
        await Assert.That(device["good"]).IsEqualTo((object)Expected);
        await Assert.That(device.ContainsKey("bad")).IsFalse();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects the same corrupt bytes when selecting the child or its whole parent.</summary>
    /// <param name="whole">Whether to select the complete struct.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SelectedCorruptNestedStreamFails(bool whole)
    {
        await using var stream = Create();
        IReadOnlyList<IReadOnlyList<string>> paths = whole ? [[Device]] : [[Device, "bad"]];
        var options = new OrcReadOptions { FieldPaths = paths };
        await Assert.That(async () => await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Honors pre-cancellation while selecting a valid nested child.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CanceledNestedReadLeavesStreamOpen()
    {
        await using var stream = Create();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var options = new OrcReadOptions { FieldPaths = [[Device, "good"]] };
        await Assert.That(async () => await OrcFile.ReadAsync(stream, options, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Creates a struct with valid and truncated integer child streams.</summary>
    /// <returns>Independent seekable ORC fixture.</returns>
    private static MemoryStream Create()
    {
        const int structure = 12;
        const int integer = 3;
        const int good = 2;
        const int bad = 3;
        return OrcFixture.Create(
            1,
            [(structure, [1], [Device]), (structure, [good, bad], ["good", "bad"]), (integer, [], []), (integer, [], [])],
            [(good, 1, [0xff, 0x0e]), (bad, 1, [0xff])],
            [(0, 0), (0, 0), (0, 0), (0, 0)]);
    }
}
