// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that nested field projections reject shared ORC type identifiers.</summary>
public sealed class OrcFieldGraphTests
{
    /// <summary>ORC struct type kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer type kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>First nested struct identifier.</summary>
    private const int LeftId = 1;

    /// <summary>Second nested struct or same-parent child identifier.</summary>
    private const int SecondId = 2;

    /// <summary>Shared child identifier in the two-parent graph.</summary>
    private const int SharedId = 3;

    /// <summary>ORC data stream kind.</summary>
    private const int DataStream = 1;

    /// <summary>Name of the shared child in the two-parent graph.</summary>
    private const string ValueField = "value";

    /// <summary>Rejects shared children even when no fields or rows are requested.</summary>
    /// <param name="sameParent">Whether the same parent repeats its child identifier.</param>
    /// <param name="empty">Whether the projection requests no fields and a zero row limit.</param>
    /// <param name="batches">Whether to enumerate batches instead of rows.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(false, false, true)]
    [Arguments(false, true, false)]
    [Arguments(false, true, true)]
    [Arguments(true, false, false)]
    [Arguments(true, false, true)]
    [Arguments(true, true, false)]
    [Arguments(true, true, true)]
    public async Task SharedChildIdsAreRejectedAsync(bool sameParent, bool empty, bool batches)
    {
        await using var source = Fixture(sameParent);
        IReadOnlyList<IReadOnlyList<string>> paths = empty ? [] : [["left", sameParent ? "a" : ValueField]];
        var options = new OrcReadOptions { FieldPaths = paths, Limit = empty ? 0 : 1 };
        if (batches)
        {
            await Assert.That(async () => await OrcFile.ReadBatchesAsync(source, options, CancellationToken.None)
                .ToArrayAsync()).Throws<FormatException>();
        }
        else
        {
            await Assert.That(async () => await OrcFile.ReadAsync(source, options, CancellationToken.None)
                .ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Builds a malformed type graph with one shared integer child.</summary>
    /// <param name="sameParent">Whether the repeated child belongs to one struct.</param>
    /// <returns>An independent ORC file.</returns>
    private static MemoryStream Fixture(bool sameParent)
    {
        (int Kind, int[] Children, string[] Names)[] types = sameParent
            ? [(StructKind, [LeftId], ["left"]), (StructKind, [SecondId, SecondId], ["a", "b"]), (IntegerKind, [], [])]
            : [(StructKind, [LeftId, SecondId], ["left", "right"]),
                (StructKind, [SharedId], [ValueField]), (StructKind, [SharedId], [ValueField]), (IntegerKind, [], [])];
        return OrcFixture.Create(1, types, [(sameParent ? SecondId : SharedId, DataStream, [0xff, 0x02])], new (int, int)[types.Length]);
    }
}
