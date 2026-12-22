// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies cancellation and stream ownership when reading projected ORC rows.</summary>
public sealed class OrcProjectionCancellationTests
{
    /// <summary>ORC integer type kind.</summary>
    private const int IntKind = 3;

    /// <summary>Number of rows in the fixture.</summary>
    private const int RowCount = 3;

    /// <summary>Rejects a canceled token before enumerating projected rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadAsync_PreCanceledProjection_Throws()
    {
        await using var stream = CreateStream();
        var options = new OrcReadOptions { Columns = ["v"] };
        await Assert.That(async () => await OrcFile.ReadAsync(stream, options, new(true)).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Observes enumeration cancellation after yielding the first projected row.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadAsync_EnumerationCanceledAfterFirstRow_Throws()
    {
        await using var stream = CreateStream();
        using var cancellation = new CancellationTokenSource();
        var options = new OrcReadOptions { Columns = ["v"] };
        await using var rows = OrcFile.ReadAsync(stream, options, CancellationToken.None).WithCancellation(cancellation.Token).GetAsyncEnumerator();

        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        await Assert.That(rows.Current["v"]).IsEqualTo((object)1);
        await cancellation.CancelAsync();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Leaves the source open for a new projected read after early iterator disposal.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadAsync_DisposedEarly_SourceCanBeReadAgain()
    {
        await using var stream = CreateStream();
        var options = new OrcReadOptions { Columns = ["v"] };
        await using (var rows = OrcFile.ReadAsync(stream, options, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            await Assert.That(rows.Current["v"]).IsEqualTo((object)1);
        }

        await Assert.That(stream.CanRead).IsTrue();
        var reread = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["v"] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(reread.Length).IsEqualTo(RowCount);
        for (var index = 0; index < RowCount; index++)
        {
            await Assert.That(reread[index]["v"]).IsEqualTo((object)(index + 1));
        }
    }

    /// <summary>Creates three integer rows with values one through three.</summary>
    /// <returns>A seekable ORC stream.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream CreateStream() => OrcFixture.Single(IntKind, RowCount, [0xfd, 0x02, 0x04, 0x06]);
}
