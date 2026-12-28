// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Sync.Tests;

/// <summary>Verifies compatibility of the explicit persistence and wire codecs.</summary>
public sealed class SyncJsonTests
{
    /// <summary>Old object payloads, missing defaults, ignored fields and nullable values retain their meaning.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ChangesPreserveObjectFormatAndDefaults()
    {
        var replica = Guid.Parse("00000000-0000-0000-0000-000000000001");
        const long clock = 2;
        var change = new SyncChange(replica, 1, clock, "escaped\"key", "escaped\nvalue", false);
        var json = JsonSerializer.Serialize(change, SyncJson.Default.SyncChange);
        await Assert.That(JsonSerializer.Deserialize(json, SyncJson.Default.SyncChange)).IsEqualTo(change);
        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("Id").GetString()).IsEqualTo(change.Id);
        var empty = JsonSerializer.Deserialize("{}", SyncJson.Default.SyncChange)!;
        await Assert.That(empty.Replica).IsEqualTo(Guid.Empty);
        await Assert.That(empty.Sequence).IsEqualTo(0L);
        await Assert.That(empty.Clock).IsEqualTo(0L);
        await Assert.That(empty.Key).IsNull();
        await Assert.That(empty.Value).IsNull();
        await Assert.That(empty.Deleted).IsFalse();
        var tombstone = change with { Value = null, Deleted = true };
        await Assert.That(JsonSerializer.Deserialize(JsonSerializer.Serialize(tombstone, SyncJson.Default.SyncChange), SyncJson.Default.SyncChange)).IsEqualTo(tombstone);
        await Assert.That(JsonSerializer.Deserialize("{\"Key\":null,\"Value\":null,\"Deleted\":false,\"Id\":\"ignored\",\"future\":{}}", SyncJson.Default.SyncChange)).IsEqualTo(empty);
        await Assert.That(JsonSerializer.Deserialize("null", SyncJson.Default.SyncChange)).IsNull();
        await Assert.That(JsonSerializer.Deserialize("{\"\\u004Bey\":\"first\",\"Key\":\"last\"}", SyncJson.Default.SyncChange)!.Key).IsEqualTo("last");
        await Assert.That(static () => JsonSerializer.Deserialize("{invalid}", SyncJson.Default.SyncChange)).Throws<JsonException>();
        await Assert.That(static () => JsonSerializer.Deserialize("{\"Sequence\":\"invalid\"}", SyncJson.Default.SyncChange)).Throws<JsonException>();
    }

    /// <summary>Both stored row arrays preserve empty, nonempty and null content.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task PersistenceArraysPreserveExistingShape()
    {
        var replica = new SyncReplica(Guid.NewGuid());
        var change = new SyncChange(replica.Id, 1, 1, "key", null, true);
        var changes = new[] { change, null! };
        var encoded = JsonSerializer.Serialize(changes, SyncJson.Default.SyncChangeArray);
        var decoded = JsonSerializer.Deserialize(encoded, SyncJson.Default.SyncChangeArray)!;
        const int expectedCount = 2;
        await Assert.That(decoded.Length).IsEqualTo(expectedCount);
        await Assert.That(decoded[0]).IsEqualTo(change);
        await Assert.That(decoded[1]).IsNull();
        await Assert.That(JsonSerializer.Serialize(Array.Empty<SyncChange>(), SyncJson.Default.SyncChangeArray)).IsEqualTo("[]");
        await Assert.That(JsonSerializer.Deserialize("[]", SyncJson.Default.SyncChangeArray)!.Length).IsEqualTo(0);
        var replicas = new[] { replica, null!, new SyncReplica(Guid.Empty) };
        var identities = JsonSerializer.Deserialize(JsonSerializer.Serialize(replicas, SyncJson.Default.SyncReplicaArray), SyncJson.Default.SyncReplicaArray)!;
        await Assert.That(identities[0]).IsEqualTo(replica);
        await Assert.That(identities[1]).IsNull();
        await Assert.That(identities[2].Id).IsEqualTo(Guid.Empty);
        await Assert.That(JsonSerializer.Deserialize("[{}]", SyncJson.Default.SyncReplicaArray)![0].Id).IsEqualTo(Guid.Empty);
        await Assert.That(JsonSerializer.Serialize(Array.Empty<SyncReplica>(), SyncJson.Default.SyncReplicaArray)).IsEqualTo("[]");
        await Assert.That(JsonSerializer.Deserialize("[]", SyncJson.Default.SyncReplicaArray)!.Length).IsEqualTo(0);
        await Assert.That(static () => JsonSerializer.Deserialize("[invalid]", SyncJson.Default.SyncChangeArray)).Throws<JsonException>();
        await Assert.That(static () => JsonSerializer.Deserialize("[invalid]", SyncJson.Default.SyncReplicaArray)).Throws<JsonException>();
    }

    /// <summary>Wrong shapes, truncated input and wrong primitive kinds fail promptly as JSON errors.</summary>
    /// <param name="json">Malformed change payload.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("1")]
    [Arguments("[]")]
    [Arguments("\"text\"")]
    [Arguments("{")]
    [Arguments("{\"Key\":\"value\"")]
    [Arguments("{\"Replica\":\"invalid\"}")]
    [Arguments("{\"Clock\":true}")]
    public async Task MalformedChangesAreRejected(string json) =>
        await Assert.That(() => JsonSerializer.Deserialize(json, SyncJson.Default.SyncChange)).Throws<JsonException>();

    /// <summary>Change arrays require an array and reject truncated documents.</summary>
    /// <param name="json">Malformed array payload.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("{}")]
    [Arguments("1")]
    [Arguments("[")]
    [Arguments("[{}")]
    public async Task MalformedChangeArraysAreRejected(string json) =>
        await Assert.That(() => JsonSerializer.Deserialize(json, SyncJson.Default.SyncChangeArray)).Throws<JsonException>();
}
