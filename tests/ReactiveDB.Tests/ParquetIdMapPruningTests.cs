// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>MAP identifier projections read only the requested physical leaf.</summary>
public sealed class ParquetIdMapPruningTests
{
    private const int KeyId = 41;
    private const int ValueId = 42;
    private const string MapName = "attributes";
    private const string KeyName = "key";
    private const string ValueName = "value";
    private const string Alias = "projected";

    /// <summary>Projects either side of a MAP while denying reads of the other chunk.</summary>
    /// <param name="keys">Whether to project keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DoesNotReadUnselectedMapLeaf(bool keys)
    {
        ParquetField[] fields = [ParquetField.Map(MapName,
            ParquetField.Scalar(KeyName, typeof(string)).WithFieldId(KeyId),
            ParquetField.Scalar(ValueName, typeof(string)).WithFieldId(ValueId))];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [MapName] = new Dictionary<string, object?> { ["first"] = "one", ["second"] = null } },
            new Dictionary<string, object?> { [MapName] = new Dictionary<string, object?>() },
            new Dictionary<string, object?> { [MapName] = null },
        ];
        await using var source = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, source, CancellationToken.None);
        var metadata = await Parquet.ReadColumnMetadataAsync(source, CancellationToken.None);
        var excluded = metadata.Single(column => column.Path[^1] == (keys ? ValueName : KeyName));
        var start = excluded.DictionaryPageOffset ?? excluded.DataPageOffset;
        await using var guarded = new GuardedStream(source.ToArray(), start, excluded.CompressedSize);
        var actual = await Parquet.ReadByFieldIdAsync(guarded,
            new Dictionary<string, int> { [Alias] = keys ? KeyId : ValueId }, CancellationToken.None).ToArrayAsync();
        await Assert.That(ParquetValueText.RenderAll(actual)).IsEquivalentTo(keys
            ? new[] { "{projected:[first,second]}", "{projected:[]}", "{projected:null}" }
            : new[] { "{projected:[one,null]}", "{projected:[]}", "{projected:null}" });
    }

    /// <summary>Rejects any read overlapping an excluded column chunk.</summary>
    private sealed class GuardedStream(byte[] bytes, long start, long length) : MemoryStream(bytes)
    {
        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            Check(count);
            return base.Read(buffer, offset, count);
        }

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer)
        {
            Check(buffer.Length);
            return base.Read(buffer);
        }

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Check(buffer.Length);
            return base.ReadAsync(buffer, cancellationToken);
        }

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            Check(count);
            return base.ReadAsync(buffer, offset, count, cancellationToken);
        }

        /// <inheritdoc/>
        public override int ReadByte()
        {
            Check(1);
            return base.ReadByte();
        }

        private void Check(int count)
        {
            if (count > 0 && Position < start + length && Position + count > start)
            {
                throw new InvalidOperationException("Read overlaps the unselected MAP leaf.");
            }
        }
    }
}
