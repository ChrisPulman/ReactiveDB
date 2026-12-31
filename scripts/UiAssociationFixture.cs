// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB;

namespace ReactiveDB.Verification;

/// <summary>Two real databases outside the installation, with their bytes captured before the shell opens them.</summary>
internal sealed class UiAssociationFixture : IDisposable
{
    /// <summary>The temporary parent directory, including database sidecars.</summary>
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("reactivedb-association-");

    /// <summary>The original database contents.</summary>
    private readonly Dictionary<string, byte[]> _original = [with(StringComparer.Ordinal)];

    /// <summary>Gets the path that exercises quoting and Unicode.</summary>
    internal string First => Path.Combine(_root.FullName, "User databases", "Café 'stock' database.dbrx");

    /// <summary>Gets the path for the handover.</summary>
    internal string Second => Path.Combine(_root.FullName, "User databases", "Second database.dbrx");

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _root.Delete(recursive: true);

    /// <summary>Creates both files with the real database engine and records their initial bytes.</summary>
    /// <param name="token">The phase deadline.</param>
    /// <returns>Completion of both writes.</returns>
    internal async Task CreateAsync(CancellationToken token)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(First)!);
        foreach (var path in new[] { First, Second })
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE proof (id INTEGER NOT NULL PRIMARY KEY);", token);
                await database.CheckpointAsync(token);
            }

            _original.Add(path, await File.ReadAllBytesAsync(path, token));
        }
    }

    /// <summary>Checks that the two original files still have exactly the same bytes.</summary>
    /// <param name="token">The phase deadline.</param>
    /// <returns>Completion of both comparisons.</returns>
    /// <exception cref="InvalidDataException">A database differs from the original.</exception>
    internal async Task RequireUnchangedAsync(CancellationToken token)
    {
        foreach (var (path, before) in _original)
        {
            var after = await File.ReadAllBytesAsync(path, token);
            if (!after.AsSpan().SequenceEqual(before))
            {
                throw new InvalidDataException($"The database '{path}' changed during the shell opens or uninstallation.");
            }
        }
    }
}
