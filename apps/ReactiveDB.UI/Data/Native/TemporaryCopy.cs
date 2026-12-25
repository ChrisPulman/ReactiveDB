// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>A place for a private copy of a database that is removed when the work ends.</summary>
internal sealed class TemporaryCopy : IDisposable
{
    /// <summary>Beginning of the names of the private directories.</summary>
    internal const string Prefix = "reactivedb-copy-";

    /// <summary>Name of every copy.</summary>
    private const string FileName = $"copy{SourceFactory.DatabaseExtension}";

    /// <summary>Age after which a copy without an open database was left behind.</summary>
    private static readonly TimeSpan AbandonedAge = TimeSpan.FromDays(1);

    /// <summary>Private directory.</summary>
    private readonly DirectoryInfo _directory;

    /// <summary>Initializes a new instance of the <see cref="TemporaryCopy"/> class and removes the copies of programs that did not end properly.</summary>
    internal TemporaryCopy()
    {
        DeleteAbandoned(System.IO.Path.GetTempPath(), TimeProvider.System.GetUtcNow().UtcDateTime - AbandonedAge);
        _directory = Directory.CreateTempSubdirectory(Prefix);
    }

    /// <summary>Gets the path of the copy.</summary>
    internal string Path => System.IO.Path.Combine(_directory.FullName, FileName);

    /// <inheritdoc/>
    public void Dispose()
    {
        try
        {
            _directory.Delete(true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A virus scanner of Windows can hold the copy for a moment. A later start removes it, and the work that used it has its result.
            System.Diagnostics.Trace.TraceInformation($"The temporary copy '{_directory.FullName}' stays for now: {error.Message}");
        }
    }

    /// <summary>Removes old copies that no program has open. They contain data that the user did not want to keep.</summary>
    /// <param name="folder">Folder with the private directories.</param>
    /// <param name="before">Copies that were created later stay.</param>
    internal static void DeleteAbandoned(string folder, DateTime before)
    {
        foreach (var directory in Directory.EnumerateDirectories(folder, $"{Prefix}*"))
        {
            try
            {
                if (Directory.GetLastWriteTimeUtc(directory) < before && !DatabaseFiles.IsLocked(System.IO.Path.Combine(directory, FileName)))
                {
                    Directory.Delete(directory, true);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The copy belongs to another user, or another window removes it at the same time.
            }
        }
    }
}
