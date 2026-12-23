// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks rejection of corrupted geometry extension checkpoint envelopes.</summary>
public sealed class GeometryStorageCorruptionTests
{
    /// <summary>Rejects an unknown extension or version without changing checkpoint bytes.</summary>
    /// <param name="unknownId">Whether to corrupt the extension identifier instead of its version.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task InvalidGeometryEnvelopeIsRejected(bool unknownId)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "geometry.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE shapes (g GEOMETRY)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO shapes VALUES ('POINT (1 2)')", CancellationToken.None);
                await database.CheckpointAsync(CancellationToken.None);
            }

            string json;
            using (var document = await JournalFiles.ReadAsync(path, CancellationToken.None))
            {
                json = document.RootElement.GetRawText();
            }

            await Assert.That(json.Contains("spatial.geometry", StringComparison.Ordinal)).IsTrue();
            var damaged = unknownId
                ? json.Replace("spatial.geometry", "invalid.geometry", StringComparison.Ordinal)
                : json.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal);
            await Assert.That(damaged).IsNotEqualTo(json);
            var payload = Encoding.UTF8.GetBytes(damaged);
            byte[] image = [.. SHA256.HashData(payload), .. payload];
            await File.WriteAllBytesAsync(path, image, CancellationToken.None);
            await Assert.That(async () =>
            {
                await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            }).Throws<InvalidDataException>();
            var after = await File.ReadAllBytesAsync(path, CancellationToken.None);
            await Assert.That(Convert.ToHexString(after)).IsEqualTo(Convert.ToHexString(image));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
