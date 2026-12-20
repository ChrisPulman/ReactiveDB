// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Identifier projections avoid decoding unrequested physical chunks.</summary>
public sealed class ParquetFieldIdPruningTests
{
    /// <summary>Fixture label for alias.</summary>
    private const string AliasName = "alias";

    /// <summary>Fixture label for group.</summary>
    private const string GroupName = "group";

    /// <summary>Fixture label for outside.</summary>
    private const string OutsideName = "outside";

    /// <summary>Fixture label for selected.</summary>
    private const string SelectedName = "selected";

    /// <summary>Fixture label for sibling.</summary>
    private const string SiblingName = "sibling";

    /// <summary>Fixture label for unused.</summary>
    private const string UnusedName = "unused";

    /// <summary>Stable selected field identifier.</summary>
    private const int SelectedId = 31;

    /// <summary>Unrelated malformed pages do not affect requested flat or nested leaves.</summary>
    /// <param name="nested">Whether the selected leaf has a nullable struct ancestor.</param>
    /// <param name="compression">Physical page codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, ParquetCompression.Uncompressed)]
    [Arguments(true, ParquetCompression.Uncompressed)]
    [Arguments(false, ParquetCompression.Gzip)]
    [Arguments(true, ParquetCompression.Gzip)]
    public async Task SkipsPoisonedUnrequestedChunks(bool nested, ParquetCompression compression)
    {
        var selected = ParquetField.Scalar(SelectedName, typeof(int)).WithFieldId(SelectedId);
        var sibling = ParquetField.Scalar(SiblingName, typeof(string));
        ParquetField[] fields = nested
            ? [ParquetField.Struct(GroupName, [selected, sibling]), ParquetField.Scalar(OutsideName, typeof(string))]
            : [selected, sibling];
        IReadOnlyDictionary<string, object?>[] rows = nested
            ? [new Dictionary<string, object?> { [GroupName] = new Dictionary<string, object?> { [SelectedName] = 1, [SiblingName] = UnusedName }, [OutsideName] = UnusedName },
                new Dictionary<string, object?> { [GroupName] = null, [OutsideName] = UnusedName }]
            : [new Dictionary<string, object?> { [SelectedName] = 1, [SiblingName] = UnusedName }, new Dictionary<string, object?> { [SelectedName] = null, [SiblingName] = UnusedName }];
        await using var source = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, source, compression, false, true, default);
        var metadata = await Parquet.ReadColumnMetadataAsync(source, default);
        var bytes = source.ToArray();
        var poisoned = 0;
        foreach (var column in metadata)
        {
            if (column.Path[^1] == SelectedName)
            {
                continue;
            }

            var offset = column.DictionaryPageOffset ?? column.DataPageOffset;
            bytes.AsSpan(checked((int)offset), checked((int)column.CompressedSize)).Fill(byte.MaxValue);
            poisoned++;
        }

        await Assert.That(poisoned).IsGreaterThan(0);
        await using var damaged = new MemoryStream(bytes);
        var actual = await Parquet.ReadByFieldIdAsync(damaged, new Dictionary<string, int> { [AliasName] = SelectedId }, default).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(actual[0].Count).IsEqualTo(1);
        await Assert.That(actual[0][AliasName]).IsEqualTo(1);
        await Assert.That(actual[1][AliasName]).IsNull();
    }
    /// <summary>Repeated struct projection never reads the unselected sibling chunk.</summary>
    /// <param name="compression">Physical page codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ParquetCompression.Uncompressed)]
    [Arguments(ParquetCompression.Gzip)]
    public async Task SkipsDeniedListStructSibling(ParquetCompression compression)
    {
        const string element = "element";
        ParquetField[] fields =
        [
            ParquetField.List(GroupName, ParquetField.Struct(element,
            [
                ParquetField.Scalar(SelectedName, typeof(int)).WithFieldId(SelectedId),
                ParquetField.Scalar(SiblingName, typeof(string)),
            ])),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?>
            {
                [GroupName] = new object?[]
                {
                    new Dictionary<string, object?> { [SelectedName] = 1, [SiblingName] = UnusedName },
                    null,
                    new Dictionary<string, object?> { [SelectedName] = null, [SiblingName] = UnusedName },
                },
            },
            new Dictionary<string, object?> { [GroupName] = Array.Empty<object?>() },
            new Dictionary<string, object?> { [GroupName] = null },
        ];
        await using var source = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, source, compression, false, true, default);
        var metadata = await Parquet.ReadColumnMetadataAsync(source, default);
        var sibling = metadata.Single(column => column.Path[^1] == SiblingName);
        var offset = sibling.DictionaryPageOffset ?? sibling.DataPageOffset;
        await Assert.That(sibling.CompressedSize).IsGreaterThan(0);
        await using var guarded = new DeniedChunkStream(source.ToArray(), offset, sibling.CompressedSize);
        var actual = await Parquet.ReadByFieldIdAsync(guarded, new Dictionary<string, int> { [AliasName] = SelectedId }, default).ToArrayAsync();
        await Assert.That(ParquetValueText.RenderAll(actual)).IsEquivalentTo(
        [
            "{alias:[1,null,null]}",
            "{alias:[]}",
            "{alias:null}",
        ]);
    }

    /// <summary>Rejects any read overlapping an unselected physical column chunk.</summary>
    private sealed class DeniedChunkStream(byte[] bytes, long start, long length) : MemoryStream(bytes)
    {
        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            CheckRead(count);
            return base.Read(buffer, offset, count);
        }

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer)
        {
            CheckRead(buffer.Length);
            return base.Read(buffer);
        }

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            CheckRead(count);
            return base.ReadAsync(buffer, offset, count, cancellationToken);
        }

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            CheckRead(buffer.Length);
            return base.ReadAsync(buffer, cancellationToken);
        }

        /// <inheritdoc/>
        public override int ReadByte()
        {
            CheckRead(1);
            return base.ReadByte();
        }

        /// <summary>Checks the requested interval before accessing the underlying bytes.</summary>
        /// <param name="count">Requested byte count.</param>
        private void CheckRead(int count)
        {
            if (count > 0 && Position < start + length && Position + count > start)
            {
                throw new IOException("An unselected sibling column chunk was read.");
            }
        }
    }}

