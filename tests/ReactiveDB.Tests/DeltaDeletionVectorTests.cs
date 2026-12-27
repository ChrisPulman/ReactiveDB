// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks deletion vector descriptors in Delta actions.</summary>
public sealed class DeltaDeletionVectorTests
{
    /// <summary>Rows that the vector file deletes.</summary>
    private const int DeletedCount = 3;

    /// <summary>Rows in the data file, more than the largest marked position.</summary>
    private const int RowCount = 31;

    /// <summary>Inline vector from the tests of an independent reader. See Fixtures/Delta/PROVENANCE.md. It marks the rows 3, 4, 7, 11, 18 and 29.</summary>
    private const string Inline = """{"storageType":"i","pathOrInlineDv":"^Bg9^0rr910000000000iXQKl0rr91000f55c8Xg0@@D72lkbi5=-{L","sizeInBytes":44,"cardinality":6}""";

    /// <summary>An independent inline vector removes exactly the rows that it marks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AppliesInlineVector()
    {
        var table = await DeltaLogFixture.NumbersAsync(RowCount, DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.AddVector(Inline));
        var snapshot = await DeltaLogFixture.LoadAsync(table);

        var rows = await snapshot.ReadAsync(table.Resolve, CancellationToken.None).Select(static row => row["n"]).ToArrayAsync();

        await Assert.That(LakehouseFixture.Describe(rows)).IsEqualTo("[0,1,2,5,6,8,9,10,12,13,14,15,16,17,19,20,21,22,23,24,25,26,27,28,30]");
    }

    /// <summary>A vector that marks a missing row does not match its data file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsPositionAfterLastRow()
    {
        var table = await DeltaLogFixture.NumbersAsync(RowCount - DeletedCount, DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.AddVector(Inline));

        await Assert.That(async () => await DeltaLogFixture.ReadAsync(table)).Throws<FormatException>().WithMessageContaining("after the end");
    }

    /// <summary>Invalid inline vectors fail before any row is returned.</summary>
    /// <param name="old">Descriptor text.</param>
    /// <param name="replacement">Damaged text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"sizeInBytes\":44", "\"sizeInBytes\":45")]
    [Arguments("\"sizeInBytes\":44", "\"sizeInBytes\":40")]
    [Arguments("\"sizeInBytes\":44", "\"sizeInBytes\":43")]
    [Arguments("\"cardinality\":6", "\"cardinality\":7")]
    [Arguments("^Bg9^", "^Bg9")]
    [Arguments("^Bg9^", "^Bg9~")]
    [Arguments("^Bg9^", "#####")]
    [Arguments("^Bg9^", "00000")]
    [Arguments("^Bg9^0rr910000000000iXQKl0rr91000f55c8Xg0@@D72lkbi5=-{L\",\"sizeInBytes\":44", "wi5b=000010000siXQKl0rr91000f55c8Xg0@@D72lkbi5=-{L\",\"sizeInBytes\":40")]
    public async Task RejectsInvalidInlineVector(string old, string replacement)
    {
        var vector = Inline.Replace(old, replacement, StringComparison.Ordinal);
        var table = await DeltaLogFixture.NumbersAsync(RowCount, DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.AddVector(vector));

        await Assert.That(async () => await DeltaLogFixture.ReadAsync(table)).Throws<FormatException>();
    }

    /// <summary>Invalid descriptors fail while the log is read.</summary>
    /// <param name="vector">Descriptor.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("5")]
    [Arguments("{}")]
    [Arguments("""{"storageType":"i","pathOrInlineDv":"00000","sizeInBytes":"4","cardinality":1}""")]
    [Arguments("""{"storageType":"i","pathOrInlineDv":"00000","sizeInBytes":1.5,"cardinality":1}""")]
    [Arguments("""{"storageType":"i","pathOrInlineDv":"00000","sizeInBytes":-1,"cardinality":1}""")]
    [Arguments("""{"storageType":"i","pathOrInlineDv":"00000","sizeInBytes":2147483648,"cardinality":1}""")]
    [Arguments("""{"storageType":"u","pathOrInlineDv":"00000","offset":2147483648,"sizeInBytes":4,"cardinality":1}""")]
    [Arguments("""{"storageType":"i","pathOrInlineDv":"","sizeInBytes":4,"cardinality":1}""")]
    [Arguments("""{"storageType":1,"pathOrInlineDv":"00000","sizeInBytes":4,"cardinality":1}""")]
    [Arguments("""{"storageType":"u","pathOrInlineDv":"short","offset":1,"sizeInBytes":4,"cardinality":1}""")]
    [Arguments("""{"storageType":"u","pathOrInlineDv":"../^-aqEH.-t@S}K{vb[*k^","offset":1,"sizeInBytes":4,"cardinality":1}""")]
    [Arguments("""{"storageType":"u","pathOrInlineDv":"C:^-aqEH.-t@S}K{vb[*k^","offset":1,"sizeInBytes":4,"cardinality":1}""")]
    public async Task RejectsInvalidDescriptor(string vector)
    {
        var table = DeltaLogFixture.Table(DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.AddVector(vector));

        await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<FormatException>();
    }

    /// <summary>Storage outside the table is rejected by name.</summary>
    /// <param name="storage">Storage type.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("p", "absolute paths")]
    [Arguments("z", "storage type 'z'")]
    public async Task RejectsUnsupportedStorage(string storage, string message)
    {
        var vector = $$"""{"storageType":"{{storage}}","pathOrInlineDv":"s3://bucket/x.bin","offset":1,"sizeInBytes":4,"cardinality":1}""";
        var table = DeltaLogFixture.Table(DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.AddVector(vector));

        await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<NotSupportedException>().WithMessageContaining(message);
    }

    /// <summary>A table without the feature cannot use deletion vectors, whatever the order of its actions is.</summary>
    /// <param name="protocolFirst">Whether the protocol comes before the file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RequiresFeature(bool protocolFirst)
    {
        var add = DeltaLogFixture.AddVector(Inline);
        var table = protocolFirst
            ? DeltaLogFixture.Table(DeltaLogFixture.LegacyProtocol, DeltaLogFixture.Metadata, add)
            : DeltaLogFixture.Table(add, DeltaLogFixture.LegacyProtocol, DeltaLogFixture.Metadata);

        await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<NotSupportedException>().WithMessageContaining("deletionVectors");
    }

    /// <summary>A null vector is the same as no vector, and one file cannot be live with two vectors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IdentifiesFilesByPathAndVector()
    {
        const string remove = """{"remove":{"path":"data.parquet","deletionVector":null}}""";
        var table = await DeltaLogFixture.NumbersAsync(RowCount, DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.Add, remove, DeltaLogFixture.AddVector(Inline));
        await Assert.That((await DeltaLogFixture.LoadAsync(table)).ActiveFiles.Count).IsEqualTo(1);

        table.Write(DeltaLogFixture.Commit, string.Join('\n', DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.Add, DeltaLogFixture.AddVector(Inline)));
        await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<FormatException>().WithMessageContaining("more than one deletion vector");
    }

    /// <summary>A vector file below a random prefix is found, and ranges outside the file are errors.</summary>
    /// <param name="offset">Declared offset.</param>
    /// <param name="size">Declared size.</param>
    /// <param name="version">File version byte.</param>
    /// <param name="isValid">Whether the vector is valid.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1", 38, 1, true)]
    [Arguments("null", 38, 1, false)]
    [Arguments("0", 38, 1, false)]
    [Arguments("2", 38, 1, false)]
    [Arguments("1", 2_147_483_647, 1, false)]
    [Arguments("1", 38, 2, false)]
    public async Task ReadsVectorFileRange(string offset, int size, int version, bool isValid)
    {
        var source = await LakehouseFixture.OpenAsync("Delta", "vector-file");
        var content = source.Files[source.Find(".bin")];
        content[0] = (byte)version;
        var location = JsonEncodedText.Encode($"a b%{DeltaLogFixture.VectorLocation}");
        var vector = $$"""{"storageType":"u","pathOrInlineDv":"{{location}}","offset":{{offset}},"sizeInBytes":{{size}},"cardinality":3}""";
        var table = await DeltaLogFixture.NumbersAsync(RowCount, DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.AddVector(vector));
        table.Files[$"a b%/{DeltaLogFixture.VectorPath}"] = content;

        if (isValid)
        {
            await Assert.That((await DeltaLogFixture.ReadAsync(table)).Length).IsEqualTo(RowCount - DeletedCount);
        }
        else
        {
            await Assert.That(async () => await DeltaLogFixture.ReadAsync(table)).Throws<FormatException>();
        }
    }

    /// <summary>A stream without a length cannot prove the vector range.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiresSeekableVectorFile()
    {
        var table = await LakehouseFixture.OpenAsync("Delta", "vector-file");
        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, table.Resolve, CancellationToken.None);
        async ValueTask<Stream> Resolve(string path, CancellationToken token) =>
            new System.IO.Compression.DeflateStream(await table.Resolve(path, token), System.IO.Compression.CompressionMode.Decompress);

        await Assert.That(async () => await snapshot.ReadAsync(Resolve, CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>().WithMessageContaining("seekable");
    }
}
