// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Files discovered for one session.</summary>
internal sealed class FileCatalog
{
    /// <summary>Gets files read by the database engine, in display order.</summary>
    internal List<string> EngineFiles { get; } = [];

    /// <summary>Gets row adapters by simple name.</summary>
#if NET11_0_OR_GREATER
    internal Dictionary<string, FileRelation> Relations { get; } = [with(StringComparer.OrdinalIgnoreCase)];
#else
    internal Dictionary<string, FileRelation> Relations { get; } = new(StringComparer.OrdinalIgnoreCase);
#endif

    /// <summary>Discovers a file, a lakehouse table, or the contents of a directory.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>The catalog.</returns>
    /// <exception cref="NotSupportedException">No adapter recognizes the path.</exception>
    internal static async Task<FileCatalog> DiscoverAsync(string path, CancellationToken cancellationToken)
    {
        var catalog = new FileCatalog();
        if (path.EndsWith(".metadata.json", StringComparison.OrdinalIgnoreCase))
        {
            catalog.Add(await FileFormats.IcebergAsync(path, cancellationToken).ConfigureAwait(false));
        }
        else if (!Directory.Exists(path))
        {
            await catalog.AddFileAsync(path, cancellationToken).ConfigureAwait(false);
        }
        else if (await FileFormats.TableAsync(path, cancellationToken).ConfigureAwait(false) is { } table)
        {
            catalog.Add(table);
        }
        else
        {
            await catalog.AddDirectoryAsync(path, cancellationToken).ConfigureAwait(false);
        }

        return catalog.EngineFiles.Count + catalog.Relations.Count != 0
            ? catalog
            : throw new NotSupportedException($"'{Path.GetFileName(path)}' contains no supported data files ({string.Join(' ', FileFormats.Extensions)}).");
    }

    /// <summary>Adds a relation, numbering names shared by files such as <c>sales.avro</c> and <c>sales.orc</c>.</summary>
    /// <param name="relation">Discovered relation.</param>
    private void Add(FileRelation relation)
    {
        var unique = relation;
        for (var suffix = 2; !Relations.TryAdd(unique.Name, unique); suffix++)
        {
            unique = relation.Rename($"{relation.Name}_{suffix}");
        }
    }

    /// <summary>Adds one file.</summary>
    /// <param name="file">Full path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Completion of discovery.</returns>
    private async Task AddFileAsync(string file, CancellationToken cancellationToken)
    {
        if (FileFormats.SqlSource(file) is not null)
        {
            EngineFiles.Add(file);
            return;
        }

        foreach (var relation in await FileFormats.RelationsAsync(file, cancellationToken).ConfigureAwait(false))
        {
            Add(relation);
        }
    }

    /// <summary>Adds the files and lakehouse tables directly inside a directory.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Completion of discovery.</returns>
    private async Task AddDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        foreach (var file in Directory.EnumerateFiles(path).Order(StringComparer.OrdinalIgnoreCase))
        {
            await AddFileAsync(file, cancellationToken).ConfigureAwait(false);
        }

        foreach (var child in Directory.EnumerateDirectories(path).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (await FileFormats.TableAsync(child, cancellationToken).ConfigureAwait(false) is { } nested)
            {
                Add(nested);
            }
        }
    }
}
