// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies the nesting limit applies to projected ORC columns.</summary>
public sealed class OrcProjectionDepthTests
{
    /// <summary>An unselected deep field does not prevent reading a shallow field, but selecting it exceeds the nesting limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadAsync_ProjectsShallowFieldBesideDeepField_AppliesDepthLimitOnlyToSelectedField()
    {
        const int structKind = 12;
        const int integerKind = 3;
        const int typeCount = 68;
        const int expectedValue = 42;
        var types = new (int Kind, int[] Children, string[] Names)[typeCount];
        const int deepColumn = 2;
        types[0] = (structKind, [1, deepColumn], ["v", "deep"]);
        types[1] = (integerKind, [], []);
        for (var index = 2; index < typeCount - 1; index++)
        {
            types[index] = (structKind, [index + 1], ["child"]);
        }

        types[^1] = (integerKind, [], []);
        await using var stream = OrcFixture.Create(
            1,
            types,
            [(1, 1, [0xff, 0x54]), (typeCount - 1, 1, [0xff, 0x02])],
            new (int, int)[typeCount]);

        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["v"] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo((object)expectedValue);

        stream.Position = 0;
        await Assert.That(async () => await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["deep"] }, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
