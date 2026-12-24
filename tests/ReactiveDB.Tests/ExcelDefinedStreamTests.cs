// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks defined-name discovery stream ownership and edge cases.</summary>
public sealed class ExcelDefinedStreamTests
{
    /// <summary>One named cell in the shared fixture.</summary>
    private const string NameXml = "<definedName name='Picked'>Data!$A$1</definedName>";

    /// <summary>A workbook without a definedNames element and an empty element both return no names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingAndEmptyDefinedNames()
    {
        await using var workbook = new MemoryStream();
        await ExcelWorkbook.WriteAsync(workbook, AsyncEnumerable.Empty<object?[]>(), "Data", CancellationToken.None);
        workbook.Position = 0;
        var missing = await ExcelWorkbook.ReadDefinedNamesAsync(workbook);
        await Assert.That(missing.Count).IsEqualTo(0);
        await Assert.That(workbook.CanRead).IsTrue();

        await using var empty = ExcelDefinedFixture.Create(string.Empty);
        var names = await ExcelWorkbook.ReadDefinedNamesAsync(empty, CancellationToken.None);
        await Assert.That(names.Count).IsEqualTo(0);
        await Assert.That(empty.CanRead).IsTrue();
    }

    /// <summary>Reads names from caller-owned seekable and forward-only streams.</summary>
    /// <param name="forwardOnly">Whether the input rejects seeking.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LeavesInputOpen(bool forwardOnly)
    {
        await using var fixture = ExcelDefinedFixture.Create(NameXml);
        await using Stream input = forwardOnly ? new ForwardStream(fixture.ToArray()) : new MemoryStream(fixture.ToArray(), writable: false);
        var names = await ExcelWorkbook.ReadDefinedNamesAsync(input, CancellationToken.None);
        await Assert.That(names.Count).IsEqualTo(1);
        await Assert.That(names[0].Name).IsEqualTo("Picked");
        await Assert.That(names[0].Expression).IsEqualTo("Data!$A$1");
        await Assert.That(input.CanRead).IsTrue();
        await Assert.That(input.CanSeek).IsEqualTo(!forwardOnly);
    }

    /// <summary>Rejects null and disposed input without changing stream ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidStreams()
    {
        await Assert.That(static async () => await ExcelWorkbook.ReadDefinedNamesAsync(null!)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await ExcelWorkbook.ReadDefinedNamesAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        var disposed = ExcelDefinedFixture.Create(NameXml);
        await disposed.DisposeAsync();
        await Assert.That(async () => await ExcelWorkbook.ReadDefinedNamesAsync(disposed, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Pre-cancellation does not consume or close the input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledInputRemainsReadable()
    {
        await using var input = ExcelDefinedFixture.Create(NameXml);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await ExcelWorkbook.ReadDefinedNamesAsync(input, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(input.CanRead).IsTrue();
        await Assert.That(input.Position).IsEqualTo(0L);
        var names = await ExcelWorkbook.ReadDefinedNamesAsync(input, CancellationToken.None);
        await Assert.That(names.Count).IsEqualTo(1);
    }

    /// <summary>Read-only memory stream that refuses seeking.</summary>
    /// <param name="bytes">Workbook bytes.</param>
    private sealed class ForwardStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}
