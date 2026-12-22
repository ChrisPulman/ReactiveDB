// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Verifies cancellation and source failures during XLSX export.</summary>
public sealed class ExcelExportCancellationTests
{
    /// <summary>Pre-cancellation stops the export before the row source is enumerated.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreCanceledExportLeavesStreamOpen()
    {
        await using var stream = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var started = false;

        await Assert.That(async () => await ExcelWorkbook.WriteAsync(stream, CancelingRows(cancellation, _ => started = true), cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(started).IsFalse();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>The export forwards cancellation to the row enumerator and leaves the destination open.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationDuringEnumerationLeavesStreamOpen()
    {
        await using var stream = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        var observed = CancellationToken.None;

        await Assert.That(async () => await ExcelWorkbook.WriteAsync(stream, CancelingRows(cancellation, token => observed = token), cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(observed).IsEqualTo(cancellation.Token);
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>A failing row source propagates its error without closing the destination.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SourceFailureLeavesStreamOpen()
    {
        await using var stream = new MemoryStream();

        await Assert.That(async () => await ExcelWorkbook.WriteAsync(stream, ThrowingRows(), CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Yields one row before requesting cancellation.</summary>
    /// <param name="source">Cancellation source owned by the test.</param>
    /// <param name="observe">Records the token supplied to the enumerator.</param>
    /// <param name="token">Token forwarded by the writer.</param>
    /// <returns>Rows interrupted by cancellation.</returns>
    private static async IAsyncEnumerable<object?[]> CancelingRows(CancellationTokenSource source, Action<CancellationToken> observe, [EnumeratorCancellation] CancellationToken token = default)
    {
        observe(token);
        await Task.Yield();
        yield return [1];
        await source.CancelAsync();
        token.ThrowIfCancellationRequested();
        yield return [1];
    }

    /// <summary>Yields one row before failing.</summary>
    /// <returns>Rows interrupted by an exception.</returns>
    /// <exception cref="InvalidOperationException">The row source fails after its first row.</exception>
    private static async IAsyncEnumerable<object?[]> ThrowingRows()
    {
        await Task.Yield();
        yield return [1];
        throw new InvalidOperationException("Row source failed.");
    }
}
