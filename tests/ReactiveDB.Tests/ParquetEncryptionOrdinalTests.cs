// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the 16-bit row group and column ordinals of encrypted Parquet files.</summary>
public sealed class ParquetEncryptionOrdinalTests
{
    /// <summary>Row groups representable in one encrypted file.</summary>
    private const int MaximumGroups = short.MaxValue + 1;

    /// <summary>AES key fixture.</summary>
    private static readonly byte[] Key = new byte[16];

    /// <summary>Writes the last representable row group and names the limit for the next one.</summary>
    /// <param name="groups">Row groups to write.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(MaximumGroups)]
    [Arguments(MaximumGroups + 1)]
    public async Task RowGroupLimitIsReported(int groups)
    {
        await using var output = new MemoryStream();
        var options = new ParquetWriteOptions { RowGroupSize = 1, Encryption = new() { KeyResolver = static _ => Key } };
        var schema = new Dictionary<string, Type> { ["id"] = typeof(int) };
        var write = async () => await Parquet.WriteAsync(Rows(groups), schema, output, options, CancellationToken.None);
        if (groups == MaximumGroups)
        {
            await Assert.That(await write()).IsEqualTo(groups);
        }
        else
        {
            await Assert.That(write).Throws<NotSupportedException>().WithMessageContaining("32768 row groups");
        }
    }

    /// <summary>Applies the same range to column and page ordinals.</summary>
    /// <param name="column">Column ordinal.</param>
    /// <param name="page">Page ordinal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(MaximumGroups, 0)]
    [Arguments(0, MaximumGroups)]
    public async Task ColumnAndPageLimitsAreReported(int column, int page)
    {
        await Assert.That(ParquetCrypto.ModuleAad([], ParquetModule.DataPage, short.MaxValue, short.MaxValue, short.MaxValue))
            .IsEquivalentTo(new byte[] { (byte)ParquetModule.DataPage, 0xFF, 0x7F, 0xFF, 0x7F, 0xFF, 0x7F });
        await Assert.That(() => ParquetCrypto.ModuleAad([], ParquetModule.DataPage, 0, column, page)).Throws<NotSupportedException>();
    }

    /// <summary>Provides one row for each requested group.</summary>
    /// <param name="count">Row count.</param>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(int count)
    {
        await Task.CompletedTask;
        for (var index = 0; index < count; index++)
        {
            yield return new Dictionary<string, object?> { ["id"] = index };
        }
    }
}
