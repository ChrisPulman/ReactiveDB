// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks defined name metadata respects namespaces and supports forward-only input.</summary>
public sealed class ExcelDefinedNamespaceTests
{
    /// <summary>Defined names in unrelated namespaces and nested elements are not workbook declarations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnrelatedAndNestedDefinedNamesAreIgnored()
    {
        const string names = "<foreign:definedName xmlns:foreign='urn:unrelated'>invalid ignored entry</foreign:definedName>"
            + "<wrapper><definedName name='Nested'>Data!$A$1</definedName></wrapper>"
            + "<definedName xmlns='' name='NoNamespace'>Data!$B$1</definedName>"
            + "<definedName name='Actual'>Data!$A$1:$B$2</definedName>";
        await using var stream = ExcelDefinedFixture.Create(names);
        var actual = await ExcelWorkbook.ReadDefinedNamesAsync(stream, CancellationToken.None);
        await Assert.That(actual.Count).IsEqualTo(1);
        await Assert.That(actual[0].Name).IsEqualTo("Actual");
        await Assert.That(actual[0].Expression).IsEqualTo("Data!$A$1:$B$2");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Forward-only reads retain metadata and leave the underlying stream open after disposal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ForwardOnlyWorkbookSupportsDefinedNameDiscovery()
    {
        const string names = "<definedName name='Global'>Data!$A$1</definedName>"
            + "<definedName name='Local' localSheetId='1' hidden='1'>'O''Brien 2'!$A$1</definedName>";
        await using var source = ExcelDefinedFixture.Create(names);
        await using (var stream = new ForwardOnly(source))
        {
            var actual = await ExcelWorkbook.ReadDefinedNamesAsync(stream);
            const int count = 2;
            await Assert.That(actual.Count).IsEqualTo(count);
            await Assert.That(actual[0].Scope).IsNull();
            await Assert.That(actual[1].Scope).IsEqualTo("O'Brien 2");
            await Assert.That(actual[1].IsHidden).IsTrue();
            await Assert.That(stream.CanRead).IsTrue();
        }

        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Exposes only forward reads while retaining ownership in the caller.</summary>
    /// <param name="inner">Caller-owned workbook stream.</param>
    private sealed class ForwardOnly(Stream inner) : Stream
    {
        /// <inheritdoc />
        public override bool CanRead => inner.CanRead;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        /// <inheritdoc />
        public override int Read(Span<byte> buffer) => inner.Read(buffer);

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);

        /// <inheritdoc />
        public override void Flush() => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
