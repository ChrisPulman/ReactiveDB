// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bracket slice bounds supplied by prepared parameters and session variables.</summary>
public sealed class BracketSlicePreparedTests
{
    /// <summary>Inclusive forward end bound.</summary>
    private const int ForwardEnd = 3;

    /// <summary>Start bound relative to the end.</summary>
    private const int RelativeStart = -3;

    /// <summary>Reversed range start.</summary>
    private const int EmptyStart = 4;

    /// <summary>Reversed range end.</summary>
    private const int EmptyEnd = 2;

    /// <summary>List projection column.</summary>
    private const string ItemsColumn = "items";

    /// <summary>Text projection column.</summary>
    private const string TextColumn = "text";

    /// <summary>Parameterized bounds are evaluated independently for each binding.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ParameterBoundsReplayAcrossListAndText()
    {
        var template = SqlParameters.Prepare("SELECT to_json([1,2,3,4,5][?:?]) AS items, 'abcde'[?:?] AS text");
        var snapshot = new Database().Current;
        var first = await template.Bind(1, ForwardEnd, 1, ForwardEnd).Query(snapshot, CancellationToken.None).SingleAsync();
        await Assert.That(first[ItemsColumn]).IsEqualTo("[1,2,3]");
        await Assert.That(first[TextColumn]).IsEqualTo("abc");
        var last = await template.Bind(RelativeStart, -1, RelativeStart, -1).Query(snapshot, CancellationToken.None).SingleAsync();
        await Assert.That(last[ItemsColumn]).IsEqualTo("[3,4,5]");
        await Assert.That(last[TextColumn]).IsEqualTo("cde");
        var empty = await template.Bind(EmptyStart, EmptyEnd, EmptyStart, EmptyEnd).Query(snapshot, CancellationToken.None).SingleAsync();
        await Assert.That(empty[ItemsColumn]).IsEqualTo("[]");
        await Assert.That(empty[TextColumn]).IsEqualTo(string.Empty);
        var replay = await template.Bind(1, ForwardEnd, 1, ForwardEnd).Query(snapshot, CancellationToken.None).SingleAsync();
        await Assert.That(replay[ItemsColumn]).IsEqualTo(first[ItemsColumn]);
        await Assert.That(replay[TextColumn]).IsEqualTo(first[TextColumn]);
    }

    /// <summary>A retained snapshot reads the current handle settings on each execution.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SessionVariableBoundsRefreshOnExecution()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET VARIABLE lo = 1", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("SET VARIABLE hi = 3", CancellationToken.None);
        var retained = database.Current;
        var template = SqlParameters.Prepare(
            "SELECT to_json([1,2,3,4,5][getvariable('lo'):getvariable('hi')]) AS items, "
            + "'abcde'[getvariable('lo'):getvariable('hi')] AS text");
        var old = await template.Bind().Query(retained, CancellationToken.None).SingleAsync();
        _ = await database.ExecuteSqlAsync("SET VARIABLE lo = -3", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("SET VARIABLE hi = -1", CancellationToken.None);
        var current = await template.Bind().Query(retained, CancellationToken.None).SingleAsync();
        await Assert.That(old[ItemsColumn]).IsEqualTo("[1,2,3]");
        await Assert.That(old[TextColumn]).IsEqualTo("abc");
        await Assert.That(current[ItemsColumn]).IsEqualTo("[3,4,5]");
        await Assert.That(current[TextColumn]).IsEqualTo("cde");
    }
}
