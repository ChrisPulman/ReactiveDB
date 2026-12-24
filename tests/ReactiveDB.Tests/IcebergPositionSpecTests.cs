// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks partition specification matching for position deletes.</summary>
public sealed class IcebergPositionSpecTests
{
    /// <summary>Applies position deletes only within the data manifest's partition specification.</summary>
    /// <param name="deleteSpecId">The delete manifest partition specification identifier.</param>
    /// <param name="expectedIds">The expected surviving row identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(7, "0,2")]
    [Arguments(8, "0,1,2")]
    public async Task MatchesPartitionSpecification(int deleteSpecId, string expectedIds)
    {
        const long sequenceNumber = 2L;
        const int dataSpecId = 7;
        const string schema = """{"type":"record","name":"spec_list","fields":[{"name":"manifest_path","type":"string"},{"name":"content","type":"int"},{"name":"sequence_number","type":"long"},{"name":"partition_spec_id","type":"int"}]}""";
        var files = await IcebergPositionFixture.CreateAsync();
        IReadOnlyDictionary<string, object?>[] manifests =
        [
            new Dictionary<string, object?> { ["manifest_path"] = "records", ["content"] = 0, ["sequence_number"] = sequenceNumber, ["partition_spec_id"] = dataSpecId },
            new Dictionary<string, object?> { ["manifest_path"] = "deletes", ["content"] = 1, ["sequence_number"] = sequenceNumber, ["partition_spec_id"] = deleteSpecId },
        ];
        await using var list = new MemoryStream();
        await AvroFile.WriteAsync(list, schema, manifests.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        files["list"] = list.ToArray();

        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();

        var identifiers = new List<object?>();
        foreach (var row in rows)
        {
            identifiers.Add(row["id"]);
        }

        await Assert.That(string.Join(",", identifiers)).IsEqualTo(expectedIds);
    }
}
