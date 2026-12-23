// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks time zone metadata during journal recovery.</summary>
public sealed class ZoneMetadataJournalTests
{
    /// <summary>Index of the time zone release in a WAL3 envelope.</summary>
    private const int ReleaseIndex = 4;

    /// <summary>Rejects a different release with a valid digest without changing the segment.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsDifferentZoneReleaseWithoutMutatingSegment()
    {
        const string release = "2025b";
        const string otherRelease = "9999z";
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "zones.dbrx");
            var token = CancellationToken.None;
            long version;
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE entries (id INTEGER)", token);
                await database.CheckpointAsync(token);
                _ = await database.ExecuteSqlAsync("INSERT INTO entries VALUES (1)", token);
                version = database.Current.Version;
            }

            var segment = Path.Combine($"{path}.wal", $"{version:D20}.wal");
            var original = await File.ReadAllBytesAsync(segment, token);
            var payload = Encoding.UTF8.GetString(original, SHA256.HashSizeInBytes, original.Length - SHA256.HashSizeInBytes);
            using (var json = JsonDocument.Parse(payload))
            {
                await Assert.That(json.RootElement[0].GetString()).IsEqualTo("ReactiveDB/WAL3");
                await Assert.That(json.RootElement[ReleaseIndex].GetString()).IsEqualTo(release);
            }

            var changed = Encoding.UTF8.GetBytes(payload.Replace(release, otherRelease, StringComparison.Ordinal));
            var corrupted = new byte[SHA256.HashSizeInBytes + changed.Length];
            SHA256.HashData(changed).CopyTo(corrupted, 0);
            changed.CopyTo(corrupted, SHA256.HashSizeInBytes);
            await File.WriteAllBytesAsync(segment, corrupted, token);
            await Assert.That(async () =>
            {
                await using var rejected = await DatabaseFile.OpenAsync(path, new(), token);
            }).Throws<InvalidDataException>();
            var after = await File.ReadAllBytesAsync(segment, token);
            await Assert.That(after.SequenceEqual(corrupted)).IsTrue();

            await File.WriteAllBytesAsync(segment, original, token);
            await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
            await Assert.That(recovered.Current.Version).IsEqualTo(version);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
