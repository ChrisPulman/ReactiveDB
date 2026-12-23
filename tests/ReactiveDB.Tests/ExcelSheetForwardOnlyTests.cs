// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks workbook sheet APIs on caller-owned forward-only streams.</summary>
public sealed class ExcelSheetForwardOnlyTests
{
    /// <summary>The first worksheet name.</summary>
    private const string First = "First";

    /// <summary>The second worksheet name.</summary>
    private const string Second = "Second";

    /// <summary>Multiple sheets round trip without querying stream position or seeking.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleSheetsOnForwardOnlyStreams()
    {
        await using var output = new ForwardStream(new MemoryStream());
        ExcelWorksheet[] sheets = [new(First, Rows("alpha")), new(Second, Rows("beta"))];
        await ExcelWorkbook.WriteSheetsAsync(output, sheets, CancellationToken.None);
        await Assert.That(output.CanWrite).IsTrue();
        var bytes = output.Bytes();
        await using var namesInput = new ForwardStream(new MemoryStream(bytes, false));
        var names = await ExcelWorkbook.ReadSheetNamesAsync(namesInput, CancellationToken.None);
        const int two = 2;
        await Assert.That(names.Count).IsEqualTo(two);
        await Assert.That(names[0]).IsEqualTo(First);
        await Assert.That(names[1]).IsEqualTo(Second);
        await Assert.That(namesInput.CanRead).IsTrue();
        await using var rowsInput = new ForwardStream(new MemoryStream(bytes, false));
        var rows = await ExcelWorkbook.ReadAllAsync(rowsInput, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(two);
        await Assert.That(rows[0].SheetName).IsEqualTo(First);
        await Assert.That(rows[0].Values[0]).IsEqualTo("alpha");
        await Assert.That(rows[1].SheetName).IsEqualTo(Second);
        await Assert.That(rows[1].Values[0]).IsEqualTo("beta");
        await Assert.That(rowsInput.CanRead).IsTrue();
        await Assert.That(output.CanSeek).IsFalse();
        await Assert.That(rowsInput.CanSeek).IsFalse();
    }

    /// <summary>Produces a single worksheet row.</summary>
    /// <param name="text">Cell text.</param>
    /// <returns>The physical row.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(string text)
    {
        await Task.CompletedTask;
        yield return [text];
    }

    /// <summary>Wraps memory storage while rejecting every seeking capability.</summary>
    /// <param name="inner">Owned fixture storage.</param>
    private sealed class ForwardStream(MemoryStream inner) : Stream
    {
        /// <inheritdoc/>
        public override bool CanRead => inner.CanRead;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => inner.CanWrite;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc/>
        public override void Flush() => inner.Flush();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        /// <inheritdoc/>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => inner.WriteAsync(buffer, cancellationToken);

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <summary>Copies the encoded workbook without exposing seeking to its producer.</summary>
        /// <returns>Workbook bytes.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal byte[] Bytes() => inner.ToArray();

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
