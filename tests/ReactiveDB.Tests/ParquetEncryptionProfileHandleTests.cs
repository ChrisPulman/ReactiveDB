// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that persistent database handles own their host encryption capabilities.</summary>
public sealed class ParquetEncryptionProfileHandleTests
{
    /// <summary>Opaque host profile name.</summary>
    private const string Profile = "host";

    /// <summary>Accepts a capability on one handle and does not persist it on reopen.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PersistentHandleRegistrationDoesNotPersist()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "profile.dbrx");
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                var read = new ParquetEncryptionReadOptions { KeyResolver = static _ => new byte[16] };
                database.RegisterParquetEncryption(Profile, read, null);
                await Assert.That(database.Current.Session.ParquetReadEncryption(Profile)).IsEqualTo(read);
                await Assert.That(() => database.RegisterParquetEncryption("invalid", null, null)).Throws<ArgumentException>();
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(() => reopened.Current.Session.ParquetReadEncryption(Profile)).Throws<UnauthorizedAccessException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
