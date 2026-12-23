// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using TUnit.Assertions.Enums;

namespace ReactiveDB.Tests;

/// <summary>Checks lazy sequential enumeration of workbook sheet sources.</summary>
public sealed class ExcelSheetSequentialTests
{
    /// <summary>First sheet name.</summary>
    private const string First = "First";

    /// <summary>Second sheet name.</summary>
    private const string Second = "Second";

    /// <summary>Third sheet name.</summary>
    private const string Third = "Third";

    /// <summary>Failure message emitted by the second source.</summary>
    private const string FailureMessage = "source failure";

    /// <summary>Expected lifecycle for three successful sheets.</summary>
    private static readonly string[] CompleteEvents =
    [
        "open:First", "start:First", "end:First", "dispose:First",
        "open:Second", "start:Second", "end:Second", "dispose:Second",
        "open:Third", "start:Third", "end:Third", "dispose:Third",
    ];

    /// <summary>Expected lifecycle when the second sheet fails.</summary>
    private static readonly string[] FailureEvents =
    [
        "open:First", "start:First", "end:First", "dispose:First",
        "open:Second", "start:Second", "fail:Second", "dispose:Second",
    ];

    /// <summary>Each sheet is opened only after the previous enumerator is disposed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WriteSheets_EnumeratesAndDisposesInOrder()
    {
        List<string> events = [];
        ExcelWorksheet[] sheets =
        [
            new(First, new TrackedRows(First, events, false)),
            new(Second, new TrackedRows(Second, events, false)),
            new(Third, new TrackedRows(Third, events, false)),
        ];
        await Assert.That(events).IsEmpty();
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None);
        await Assert.That(events).IsEquivalentTo(CompleteEvents, CollectionOrdering.Matching);
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanWrite).IsTrue();
        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadAllAsync(stream, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 3;
        const int last = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0].SheetName).IsEqualTo(First);
        await Assert.That(rows[0].Values[0]).IsEqualTo(First);
        await Assert.That(rows[1].SheetName).IsEqualTo(Second);
        await Assert.That(rows[1].Values[0]).IsEqualTo(Second);
        await Assert.That(rows[last].SheetName).IsEqualTo(Third);
        await Assert.That(rows[last].Values[0]).IsEqualTo(Third);
    }

    /// <summary>A failure disposes the current source and never opens later sources or closes the destination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WriteSheets_LaterSourceFails_LeavesSubsequentSourceUntouched()
    {
        List<string> events = [];
        ExcelWorksheet[] sheets =
        [
            new(First, new TrackedRows(First, events, false)),
            new(Second, new TrackedRows(Second, events, true)),
            new(Third, new TrackedRows(Third, events, false)),
        ];
        await using var stream = new MemoryStream();
        var error = await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(error!.Message).IsEqualTo(FailureMessage);
        await Assert.That(events).IsEquivalentTo(FailureEvents, CollectionOrdering.Matching);
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Records acquisition, enumeration and disposal of one sheet source.</summary>
    /// <param name="name">Sheet label.</param>
    /// <param name="events">Lifecycle event sink.</param>
    /// <param name="fail">Whether to fail after the first row.</param>
    private sealed class TrackedRows(string name, List<string> events, bool fail) : IAsyncEnumerable<object?[]>
    {
        /// <inheritdoc/>
        public IAsyncEnumerator<object?[]> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            events.Add($"open:{name}");
            return new TrackedEnumerator(Enumerate(cancellationToken).GetAsyncEnumerator(cancellationToken), name, events);
        }

        /// <summary>Yields one row and optionally throws when resumed.</summary>
        /// <param name="token">Enumeration cancellation.</param>
        /// <returns>The sheet rows.</returns>
        /// <exception cref="InvalidOperationException">The configured source fails.</exception>
        private async IAsyncEnumerable<object?[]> Enumerate([EnumeratorCancellation] CancellationToken token = default)
        {
            events.Add($"start:{name}");
            token.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return [name];
            if (fail)
            {
                events.Add($"fail:{name}");
                throw new InvalidOperationException(FailureMessage);
            }

            events.Add($"end:{name}");
        }
    }

    /// <summary>Records actual enumerator disposal independently of iterator completion.</summary>
    /// <param name="inner">Wrapped enumerator.</param>
    /// <param name="name">Sheet label.</param>
    /// <param name="events">Lifecycle event sink.</param>
    private sealed class TrackedEnumerator(IAsyncEnumerator<object?[]> inner, string name, List<string> events) : IAsyncEnumerator<object?[]>
    {
        /// <inheritdoc/>
        public object?[] Current => inner.Current;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ValueTask<bool> MoveNextAsync() => inner.MoveNextAsync();

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            events.Add($"dispose:{name}");
        }
    }
}
