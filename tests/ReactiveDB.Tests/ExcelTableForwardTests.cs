// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structured table APIs on forward-only caller-owned inputs.</summary>
public sealed class ExcelTableForwardTests
{
    /// <summary>Structured table name.</summary>
    private const string TableName = "Sensors";

    /// <summary>Typed read operation selector.</summary>
    private const int TypedOperation = 2;

    /// <summary>Expected data row count.</summary>
    private const int DataRows = 2;

    /// <summary>First data value.</summary>
    private const decimal FirstValue = 10M;

    /// <summary>Second data value.</summary>
    private const decimal SecondValue = 20M;

    /// <summary>Discovery and both row-reading modes buffer forward input without closing it.</summary>
    /// <param name="operation">Discovery, raw read or typed read.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(TypedOperation)]
    public async Task ForwardOnlyInputSupportsTableApis(int operation)
    {
        await using var fixture = ExcelTableFixture.Create();
        await using var input = new ForwardInput(fixture.ToArray());
        if (operation == 0)
        {
            var tables = await ExcelWorkbook.ReadTablesAsync(input, CancellationToken.None);
            await Assert.That(tables.Count).IsEqualTo(1);
            await Assert.That(tables[0].Name).IsEqualTo(TableName);
            await Assert.That(tables[0].Reference).IsEqualTo("B2:C5");
        }
        else
        {
            var sequence = operation == TypedOperation
                ? ExcelWorkbook.ReadTableTypedAsync(input, TableName, CancellationToken.None)
                : ExcelWorkbook.ReadTableAsync(input, TableName, CancellationToken.None);
            var rows = await sequence.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(DataRows);
            await Assert.That(rows[0][1]).IsEqualTo(FirstValue);
            await Assert.That(rows[1][1]).IsEqualTo(SecondValue);
        }

        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Malformed metadata is rejected without transferring ownership of forward input.</summary>
    /// <param name="operation">Discovery, raw read or typed read.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(TypedOperation)]
    public async Task MalformedTableLeavesForwardInputOpen(int operation)
    {
        await using var fixture = ExcelTableFixture.Create(table: "<table displayName='Sensors' ref='invalid'/>");
        await using var input = new ForwardInput(fixture.ToArray());
        if (operation == 0)
        {
            await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(input, CancellationToken.None)).Throws<InvalidDataException>();
        }
        else
        {
            var sequence = operation == TypedOperation
                ? ExcelWorkbook.ReadTableTypedAsync(input, TableName, CancellationToken.None)
                : ExcelWorkbook.ReadTableAsync(input, TableName, CancellationToken.None);
            await Assert.That(async () => await sequence.ToArrayAsync()).Throws<InvalidDataException>();
        }

        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Reads bytes without exposing seek, length or position capabilities.</summary>
    /// <param name="bytes">Complete workbook bytes.</param>
    private sealed class ForwardInput(byte[] bytes) : Stream
    {
        /// <summary>Backing read cursor.</summary>
        private readonly MemoryStream _source = new(bytes);

        /// <inheritdoc/>
        public override bool CanRead => _source.CanRead;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => false;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => _source.Read(buffer, offset, count);

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => _source.ReadAsync(buffer, cancellationToken);

        /// <inheritdoc/>
        public override void Flush() => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _source.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
