// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ORC export schema validation completes before writing any bytes.</summary>
public sealed class OrcExportSchemaTests
{
    /// <summary>Field name used in the test schema.</summary>
    private const string ColumnName = "value";

    /// <summary>First unsupported stripe row bound.</summary>
    private const int ExcessiveStripe = 1_000_001;

    /// <summary>First unsupported schema width.</summary>
    private const int ExcessiveColumns = 1_025;

    /// <summary>Unsupported column kind.</summary>
    private const OrcColumnKind UnknownKind = (OrcColumnKind)99;

    /// <summary>All required arguments reject null without writing a header.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullArgumentsAreRejectedBeforeWrite()
    {
        await using var output = new MemoryStream();
        OrcColumn[] columns = [new(ColumnName, OrcColumnKind.Int)];
        var rows = AsyncEnumerable.Empty<object?[]>();
        await Assert.That(async () => await OrcFile.WriteAsync(null!, columns, rows, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await OrcFile.WriteAsync(output, null!, rows, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await OrcFile.WriteAsync(output, columns, null!, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Checks the UTF-8 byte limit independently of character count.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOversizedName()
    {
        const int characters = 2049;
        await using var output = new MemoryStream();
        OrcColumn[] columns = [new(new string('é', characters), OrcColumnKind.Int)];
        await Assert.That(async () => await OrcFile.WriteAsync(output, columns, AsyncEnumerable.Empty<object?[]>())).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Invalid identifiers and malformed UTF-16 names cannot create partial files.</summary>
    /// <param name="name">Invalid column name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("a\0b")]
    [Arguments("\ud800")]
    [Arguments(null)]
    public async Task InvalidNamesAreRejectedBeforeWrite(string? name)
    {
        await using var output = new MemoryStream();
        OrcColumn[] columns = [new(name!, OrcColumnKind.Int)];
        await Assert.That(async () => await OrcFile.WriteAsync(output, columns, AsyncEnumerable.Empty<object?[]>())).Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Empty, duplicate and null column definitions fail before emitting the header.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidColumnCollectionsAreRejected()
    {
        OrcColumn[][] schemas = [[], [null!], [new("x", OrcColumnKind.Int), new("x", OrcColumnKind.Long)]];
        foreach (var columns in schemas)
        {
            await using var output = new MemoryStream();
            await Assert.That(async () => await OrcFile.WriteAsync(output, columns, AsyncEnumerable.Empty<object?[]>())).Throws<ArgumentException>();
            await Assert.That(output.Length).IsEqualTo(0L);
        }
    }

    /// <summary>Unsupported enum values and schema widths are rejected as range errors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidKindAndSchemaWidthAreRejected()
    {
        await using var output = new MemoryStream();
        OrcColumn[] invalid = [new(ColumnName, UnknownKind)];
        await Assert.That(async () => await OrcFile.WriteAsync(output, invalid, AsyncEnumerable.Empty<object?[]>())).Throws<ArgumentOutOfRangeException>();
        var oversized = new OrcColumn[ExcessiveColumns];
        for (var index = 0; index < oversized.Length; index++)
        {
            oversized[index] = new(index.ToString(System.Globalization.CultureInfo.InvariantCulture), OrcColumnKind.Int);
        }

        await Assert.That(async () => await OrcFile.WriteAsync(output, oversized, AsyncEnumerable.Empty<object?[]>())).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Stripe bounds are validated before a file header is emitted.</summary>
    /// <param name="stripeRows">Invalid stripe row bound.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(ExcessiveStripe)]
    public async Task InvalidStripeSizeIsRejected(int stripeRows)
    {
        await using var output = new MemoryStream();
        OrcColumn[] columns = [new(ColumnName, OrcColumnKind.Int)];
        await Assert.That(async () => await OrcFile.WriteAsync(output, columns, AsyncEnumerable.Empty<object?[]>(), stripeRows, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>A read-only destination is rejected without taking ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadOnlyDestinationIsRejected()
    {
        await using var output = new MemoryStream([], writable: false);
        OrcColumn[] columns = [new(ColumnName, OrcColumnKind.Int)];
        await Assert.That(async () => await OrcFile.WriteAsync(output, columns, AsyncEnumerable.Empty<object?[]>())).Throws<ArgumentException>();
        await Assert.That(output.CanRead).IsTrue();
    }
}
