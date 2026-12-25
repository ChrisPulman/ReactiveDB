// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>Reads databases that cannot be opened in place: those that another program uses, and damaged ones. The original files are never changed.</summary>
internal static class DatabaseRecovery
{
    /// <summary>Copies made of a database that another program keeps changing.</summary>
    private const int Attempts = 5;

    /// <summary>Opens a private copy of a database, which stays as it was at this moment.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="askKey">Question about tables created by .NET applications, or null.</param>
    /// <param name="cancellationToken">Stops copying and opening.</param>
    /// <returns>A read-only session that removes the copy when it closes.</returns>
    /// <exception cref="InvalidDataException">The database is damaged.</exception>
    internal static async Task<NativeSession> OpenCopyAsync(string path, Func<UnknownTable, CancellationToken, Task<string?>>? askKey, CancellationToken cancellationToken)
    {
        var attempts = Attempts;
        while (true)
        {
            attempts--;
            var copy = new TemporaryCopy();
            try
            {
                await DatabaseFiles.CopyAsync(path, copy.Path, long.MaxValue, cancellationToken).ConfigureAwait(false);
                var options = new NativeOpenOptions { IsReadOnly = true, AskKey = askKey, Owned = copy };
                var store = await NativeStore.OpenAsync(copy.Path, options, cancellationToken).ConfigureAwait(false);
                store.WorkingFolder = NativeStore.Root(path);
                State.MemoryTrim.Shared.AfterOpening();
                return new(store, $"{Path.GetFileName(path)} (copy)", $"Private copy of {path} from {TimeProvider.System.GetLocalNow():t}");
            }
            catch (Exception error) when (attempts > 0 && error is IOException or InvalidDataException)
            {
                // The other program merged or wrote its change log while the files were copied.
                copy.Dispose();
            }
            catch
            {
                copy.Dispose();
                throw;
            }
        }
    }

    /// <summary>Finds the versions of a damaged database that can still be read.</summary>
    /// <param name="path">Path of a database that no program has open.</param>
    /// <param name="progress">Receives the current step, or null.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Readable versions, newest first, and the number of newer ones that are lost.</returns>
    internal static async Task<(IReadOnlyList<DatabaseVersion> Readable, int Lost)> FindAsync(string path, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var versions = await NativeMaintenance.VersionsAsync(path, cancellationToken).ConfigureAwait(false);

        // Each version contains the earlier ones, so damage to one makes every later one unreadable.
        var lost = 0;
        var end = versions.Count;
        while (lost < end)
        {
            var middle = lost + ((end - lost) >> 1);
            progress?.Report($"Trying version {versions[middle].Version:N0}");
            if (await CanReadAsync(path, versions[middle].Version, cancellationToken).ConfigureAwait(false))
            {
                end = middle;
            }
            else
            {
                lost = middle + 1;
            }
        }

        var readable = new List<DatabaseVersion>(versions.Count - lost);
        for (var index = lost; index < versions.Count; index++)
        {
            readable.Add(versions[index]);
        }

        return (readable, lost);
    }

    /// <summary>Writes a readable version of a damaged database to a new file.</summary>
    /// <param name="path">Path of a database that no program has open.</param>
    /// <param name="version">Readable version.</param>
    /// <param name="destination">Path of the new database.</param>
    /// <param name="progress">Receives the current step, or null.</param>
    /// <param name="cancellationToken">Stops before the new database exists.</param>
    /// <returns>Completion after the new database was written.</returns>
    /// <exception cref="IOException">The destination already exists.</exception>
    internal static async Task RecoverAsync(string path, long version, string destination, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(destination);
        if (File.Exists(full) || Directory.Exists(DatabaseFiles.Log(full)))
        {
            throw new IOException($"'{Path.GetFileName(full)}' already exists. Choose another name for the recovered database.");
        }

        progress?.Report("Reading the earlier version");
        using var copy = new TemporaryCopy();
        await DatabaseFiles.CopyAsync(path, copy.Path, version, cancellationToken).ConfigureAwait(false);
        var (file, schema) = await OpenAsync(copy.Path, cancellationToken).ConfigureAwait(false);
        await using (file.ConfigureAwait(false))
        {
            progress?.Report("Writing the recovered database");
            await DatabaseBackup.WriteAsync(file.Current, full, schema, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Tries to read one version.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="version">Version.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Whether the version is not damaged.</returns>
    private static async Task<bool> CanReadAsync(string path, long version, CancellationToken cancellationToken)
    {
        using var copy = new TemporaryCopy();
        await DatabaseFiles.CopyAsync(path, copy.Path, version, cancellationToken).ConfigureAwait(false);
        try
        {
            var (file, _) = await OpenAsync(copy.Path, cancellationToken).ConfigureAwait(false);
            await file.DisposeAsync().ConfigureAwait(false);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Opens a copy without asking about tables created by .NET applications.</summary>
    /// <param name="path">Path of the copy.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The open file and its schema.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<(DatabaseFile File, DatabaseSchema Schema)> OpenAsync(string path, CancellationToken cancellationToken) => ApplicationTables.RegisterAsync(
        async schema => (await DatabaseFile.OpenAsync(path, schema, cancellationToken).ConfigureAwait(false), schema),
        []);
}
