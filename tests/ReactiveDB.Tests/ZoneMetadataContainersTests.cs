// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks emitted catalog checkpoint payloads carry the pinned zone metadata across containers.</summary>
public sealed class ZoneMetadataContainersTests
{
    /// <summary>Zone version payload position.</summary>
    private const int ZoneSlot = 3;

    /// <summary>Format generation three selector.</summary>
    private const int FormatThree = 2;

    /// <summary>Every supported checkpoint container carries an actual string zone version in Checkpoint4.</summary>
    /// <param name="container">Legacy, paged or format-three selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(FormatThree)]
    public async Task EmittedPayloadIncludesPinnedVersion(int container)
    {
        using var root = new TransferRoot();
        var path = root.Combine("zones.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE SCHEMA zones", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE zones.events (id INTEGER)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO zones.events VALUES (1)", token);
            switch (container)
            {
                case 0:
                {
                    await database.CheckpointAsync(token);
                    break;
                }

                case 1:
                {
                    await database.CheckpointPagedAsync(token);
                    break;
                }

                default:
                {
                    await database.CheckpointFormat3Async(token);
                    break;
                }
            }
        }

        using var payload = await JournalFiles.ReadAsync(path, token);
        await Assert.That(payload.RootElement[0].GetString()).IsEqualTo("ReactiveDB/Checkpoint4");
        await Assert.That(payload.RootElement[ZoneSlot].ValueKind).IsEqualTo(JsonValueKind.String);
        await Assert.That(payload.RootElement[ZoneSlot].GetString()).IsEqualTo("2025b");
        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        var row = await restored.Current.QuerySql("SELECT id FROM zones.events", token).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1);
    }
}
