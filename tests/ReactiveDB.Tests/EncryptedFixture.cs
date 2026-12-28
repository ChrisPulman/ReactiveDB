// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Owns a temporary directory with one encrypted database and its host keys.</summary>
internal sealed class EncryptedFixture : IDisposable
{
    /// <summary>Text that must never appear in a protected file.</summary>
    internal const string Marker = "PLAINTEXT-MARKER-7c1d";

    /// <summary>Identifier of the first wrapping key.</summary>
    internal const string FirstKey = "key-2026-a";

    /// <summary>Identifier of the second wrapping key.</summary>
    internal const string SecondKey = "key-2026-b";

    /// <summary>Seed of the first wrapping key.</summary>
    internal const byte FirstSeed = 1;

    /// <summary>Seed of the second wrapping key.</summary>
    internal const byte SecondSeed = 2;

    /// <summary>Rows inserted before the first checkpoint.</summary>
    internal const int SeededRows = 40;

    /// <summary>Temporary directory.</summary>
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

    /// <summary>Gets the encoded marker.</summary>
    internal static ReadOnlySpan<byte> MarkerBytes => "PLAINTEXT-MARKER-7c1d"u8;

    /// <summary>Gets the temporary directory path.</summary>
    internal string Root => _directory.FullName;

    /// <summary>Gets the database path.</summary>
    internal string Database => Path.Combine(Root, "secure.dbrx");

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _directory.Delete(true);

    /// <summary>Creates a reproducible wrapping key.</summary>
    /// <param name="seed">Key selector.</param>
    /// <returns>Thirty-two bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte[] Key(byte seed) => SHA256.HashData([seed]);

    /// <summary>Creates a ring with the first key only.</summary>
    /// <returns>Owned key ring.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static DatabaseKeyRing Ring() => new(FirstKey, Key(FirstSeed));

    /// <summary>Creates a ring that knows both keys and uses the second one for new envelopes.</summary>
    /// <returns>Owned key ring.</returns>
    internal static DatabaseKeyRing BothKeys()
    {
        var ring = Ring();
        ring.Rotate(SecondKey, Key(SecondSeed));
        return ring;
    }

    /// <summary>Opens a database through the public options.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="provider">Host keys, or null for an unencrypted database.</param>
    /// <returns>Open database.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ValueTask<DatabaseFile> OpenAsync(string path, IDatabaseKeyProvider? provider) =>
        DatabaseFile.OpenAsync(path, new(), new DatabaseFileOptions { KeyProvider = provider }, CancellationToken.None);

    /// <summary>Opens a database whose writes and barriers pass through a recorder.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="provider">Host keys.</param>
    /// <param name="recorder">Fault injection.</param>
    /// <returns>Open database.</returns>
    internal static ValueTask<DatabaseFile> OpenAsync(string path, IDatabaseKeyProvider provider, EncryptedStepRecorder recorder)
    {
        var storage = new DatabaseFileStorage(DatabaseFile.WriteFileAsync, CheckpointPages.WriteAsync, new(recorder), recorder.WriteAsync);
        return DatabaseFile.OpenCoreAsync(path, new(), storage, provider, CancellationToken.None);
    }

    /// <summary>Creates a table with an index and marked rows.</summary>
    /// <param name="database">New database.</param>
    /// <returns>Completion of two commits.</returns>
    internal static async Task SeedAsync(DatabaseFile database)
    {
        _ = await database.ExecuteSqlAsync("CREATE TABLE secrets (id INTEGER PRIMARY KEY, note VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE INDEX secret_notes ON secrets (note)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"INSERT INTO secrets SELECT i, '{Marker}-' || i FROM range({SeededRows}) t(i)", CancellationToken.None);
    }

    /// <summary>Adds one marked row.</summary>
    /// <param name="database">Seeded database.</param>
    /// <param name="id">New identity.</param>
    /// <returns>Completion of the commit.</returns>
    internal static async Task InsertAsync(DatabaseFile database, int id) =>
        _ = await database.ExecuteSqlAsync($"INSERT INTO secrets VALUES ({id}, '{Marker}-{id}')", CancellationToken.None);

    /// <summary>Publishes a checkpoint in one format.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="layout">Checkpoint format.</param>
    /// <returns>Completion of publication.</returns>
    internal static ValueTask CheckpointAsync(DatabaseFile database, int layout) => (CheckpointLayout)layout switch
    {
        CheckpointLayout.Paged => database.CheckpointPagedAsync(CancellationToken.None),
        CheckpointLayout.Format3 => database.CheckpointFormat3Async(CancellationToken.None),
        _ => database.CheckpointAsync(CancellationToken.None),
    };

    /// <summary>Counts rows whose text is intact.</summary>
    /// <param name="snapshot">Catalog to read.</param>
    /// <returns>Matching row count.</returns>
    internal static async Task<int> CountAsync(DatabaseSnapshot snapshot) =>
        await snapshot.QuerySql($"SELECT id FROM secrets WHERE note = '{Marker}-' || id", CancellationToken.None).CountAsync();

    /// <summary>Copies the checkpoint and journal of a closed or idle database.</summary>
    /// <param name="source">Database path.</param>
    /// <param name="destination">New database path.</param>
    internal static void Copy(string source, string destination)
    {
        File.Copy(source, destination, true);
        var journal = $"{source}.wal";
        if (!Directory.Exists(journal))
        {
            return;
        }

        _ = Directory.CreateDirectory($"{destination}.wal");
        foreach (var segment in Directory.GetFiles(journal, "*.wal"))
        {
            File.Copy(segment, Path.Combine($"{destination}.wal", Path.GetFileName(segment)), true);
        }
    }

    /// <summary>Finds text or key material that must stay secret.</summary>
    /// <param name="content">Stored bytes or encoded messages.</param>
    /// <returns>Whether the content leaks plaintext or a wrapping key.</returns>
    internal static bool Leaks(ReadOnlySpan<byte> content)
    {
        if (content.IndexOf(MarkerBytes) >= 0 || content.IndexOf("secret_notes"u8) >= 0)
        {
            return true;
        }

        foreach (var seed in new[] { FirstSeed, SecondSeed })
        {
            var key = Key(seed);
            if (content.IndexOf(key) >= 0
                || content.IndexOf(Encoding.ASCII.GetBytes(Convert.ToHexString(key))) >= 0
                || content.IndexOf(Encoding.ASCII.GetBytes(Convert.ToHexStringLower(key))) >= 0
                || content.IndexOf(Encoding.ASCII.GetBytes(Convert.ToBase64String(key))) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Lists every checkpoint, segment and staged file below the directory.</summary>
    /// <returns>Files except the empty lock files.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal string[] Files() => Array.FindAll(Directory.GetFiles(Root, "*", SearchOption.AllDirectories), static path => !path.EndsWith(".lock", StringComparison.Ordinal));
}
