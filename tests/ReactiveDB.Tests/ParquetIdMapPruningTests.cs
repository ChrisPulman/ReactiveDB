// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>MAP identifier projections read only the requested physical leaf.</summary>
public sealed class ParquetIdMapPruningTests
{
    /// <summary>Stable key identifier.</summary>
    private const int KeyId = 41;

    /// <summary>Stable value identifier.</summary>
    private const int ValueId = 42;

    /// <summary>Map name.</summary>
    private const string MapName = "attributes";

    /// <summary>Key leaf name.</summary>
    private const string KeyName = "key";

    /// <summary>Value leaf name.</summary>
    private const string ValueName = "value";

    /// <summary>Projects either side of a MAP while denying reads of the other chunk.</summary>
    /// <param name="keys">Whether to project keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DoesNotReadUnselectedMapLeaf(bool keys)
    {
        ParquetField[] fields = [ParquetField.Map(
            MapName,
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
        await using var guarded = await ParquetDeniedChunkStream.CreateAsync(source, keys ? ValueName : KeyName);
        var projection = new Dictionary<string, int> { ["projected"] = keys ? KeyId : ValueId };
        var actual = await Parquet.ReadByFieldIdAsync(guarded, projection, CancellationToken.None).ToArrayAsync();
        var first = keys ? "{projected:[first,second]}" : "{projected:[one,null]}";
        await Assert.That(ParquetValueText.RenderAll(actual)).IsEquivalentTo([first, "{projected:[]}", "{projected:null}"]);
    }
}
