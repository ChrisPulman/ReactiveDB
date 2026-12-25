// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Data;

/// <summary>Files discovered for one session, and the entries that the user added for them.</summary>
internal sealed class FileCatalog
{
    /// <summary>Text files of a directory whose options are detected at once. The others are examined by the first query that reads them.</summary>
    private const int DetectedFiles = 200;

    /// <summary>Parquet files whose row count is read at once.</summary>
    private const int CountedFiles = 100;

    /// <summary>Protects the relations, which change when text options change.</summary>
    private readonly Lock _gate = new();

    /// <summary>Opened file or directory.</summary>
    private readonly string _path;

    /// <summary>Relations in display order.</summary>
    private readonly List<FileRelation> _relations = [];

    /// <summary>Positions of relations by name.</summary>
    private readonly Dictionary<string, int> _names = NativeWords.Map<int>();

    /// <summary>State of the files when they were listed.</summary>
    private FileStamps _stamps;

    /// <summary>One while the files are read again.</summary>
    private int _refreshing;

    /// <summary>Initializes a new instance of the <see cref="FileCatalog"/> class.</summary>
    /// <param name="path">Opened file or directory.</param>
    /// <param name="stamps">State of the files.</param>
    private FileCatalog(string path, FileStamps stamps)
    {
        _path = path;
        _stamps = stamps;
    }

    /// <summary>Gets the relations in display order.</summary>
    internal FileRelation[] Relations
    {
        get
        {
            lock (_gate)
            {
                return [.. _relations];
            }
        }
    }

    /// <summary>Gets a remark about files that are not listed, or null when all are.</summary>
    internal string? Notice { get; private set; }

    /// <summary>Discovers a file, a lakehouse table, or the contents of a directory.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>The catalog.</returns>
    /// <exception cref="NotSupportedException">No adapter recognizes the path.</exception>
    internal static async Task<FileCatalog> DiscoverAsync(string path, CancellationToken cancellationToken)
    {
        var catalog = await ReadAsync(path, cancellationToken).ConfigureAwait(false);
        return catalog._relations.Count != 0
            ? catalog
            : throw new NotSupportedException($"'{Path.GetFileName(path)}' contains no supported data files ({string.Join(' ', FileFormats.Extensions)}).");
    }

    /// <summary>Finds a relation by the name shown in the explorer.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The relation, or null.</returns>
    internal FileRelation? Find(string name)
    {
        lock (_gate)
        {
            return _names.TryGetValue(name, out var index) ? _relations[index] : null;
        }
    }

    /// <summary>Finds the first relation of a file.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The relation, or null.</returns>
    internal FileRelation? FindPath(string path)
    {
        lock (_gate)
        {
            return _relations.Find(relation => relation.Origin.Path == path);
        }
    }

    /// <summary>Finds a relation that the application decodes by its name in SQL.</summary>
    /// <param name="source">Simple SQL name.</param>
    /// <returns>The relation, or null.</returns>
    internal FileRelation? FindDecoded(ReadOnlySpan<char> source)
    {
        lock (_gate)
        {
            foreach (var relation in _relations)
            {
                if (relation.Open is not null && source.Equals(relation.Source, StringComparison.OrdinalIgnoreCase))
                {
                    return relation;
                }
            }

            return null;
        }
    }

    /// <summary>Changes how a text file is read.</summary>
    /// <param name="name">Name shown in the explorer.</param>
    /// <param name="options">New options.</param>
    /// <exception cref="ArgumentException">The relation is not a text file.</exception>
    /// <exception cref="NotSupportedException">The options need the file to be decoded, which is not possible for a group of files.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void SetText(string name, TextOptions options) => Change(name, current => WithText(current, options));

    /// <summary>Changes how the objects of a JSON file become rows.</summary>
    /// <param name="name">Name shown in the explorer.</param>
    /// <param name="layout">New way.</param>
    /// <exception cref="ArgumentException">The relation is not a JSON file.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void SetJson(string name, JsonLayout layout) => Change(name, current => WithJson(current, layout));

    /// <summary>Adds an entry, such as an older version of a table.</summary>
    /// <param name="relation">Entry.</param>
    /// <returns>The entry with a name that no other one has.</returns>
    internal FileRelation Add(FileRelation relation)
    {
        lock (_gate)
        {
            var unique = Distinct(relation, _relations.Count);
            var name = unique.Name;
            for (var suffix = 2; !_names.TryAdd(name, _relations.Count); suffix++)
            {
                name = $"{unique.Name}_{suffix.ToString(CultureInfo.InvariantCulture)}";
            }

            unique = unique with { Name = name };
            _relations.Add(unique);
            return unique;
        }
    }

    /// <summary>Reads the columns of a file again, because its limits have changed.</summary>
    /// <param name="path">Full path.</param>
    internal void Renew(string path)
    {
        lock (_gate)
        {
            for (var index = 0; index < _relations.Count; index++)
            {
                if (_relations[index].Origin.Path == path)
                {
                    _relations[index] = _relations[index].Fresh();
                }
            }
        }
    }

    /// <summary>Removes an entry that the user added. The files stay.</summary>
    /// <param name="name">Name shown in the explorer.</param>
    internal void Remove(string name)
    {
        lock (_gate)
        {
            if (_names.TryGetValue(name, out var index) && _relations[index].Origin.IsAdded)
            {
                _relations.RemoveAt(index);
                Number();
            }
        }
    }

    /// <summary>Compares the files with the listed ones and reads them again when they differ. Options and added entries stay.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>What has changed.</returns>
    internal async Task<FileChanges> RefreshAsync(CancellationToken cancellationToken)
    {
        if (!Path.Exists(_path) || Interlocked.Exchange(ref _refreshing, 1) != 0)
        {
            return FileChanges.None;
        }

        try
        {
            var stamps = FileStamps.Read(_path, cancellationToken);
            var changes = stamps.Compare(_stamps);
            if (changes.IsEmpty)
            {
                return changes;
            }

            var latest = await ReadAsync(_path, cancellationToken).ConfigureAwait(false);
            var renewed = new Dictionary<FileRelation, FileRelation>(ReferenceEqualityComparer.Instance);
            foreach (var relation in Relations)
            {
                if (relation.Origin.IsAdded)
                {
                    renewed[relation] = await RenewAsync(relation, cancellationToken).ConfigureAwait(false);
                }
            }

            Replace(latest, renewed);
            return changes;
        }
        finally
        {
            _ = Interlocked.Exchange(ref _refreshing, 0);
        }
    }

    /// <summary>Reads a file, a lake table, or the contents of a directory.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The catalog, which can be empty.</returns>
    private static async Task<FileCatalog> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var catalog = new FileCatalog(path, FileStamps.Read(path, cancellationToken));
        if (path.EndsWith(".metadata.json", StringComparison.OrdinalIgnoreCase))
        {
            _ = catalog.Add(await FileFormats.IcebergAsync(path, cancellationToken).ConfigureAwait(false));
        }
        else if (!Directory.Exists(path))
        {
            foreach (var relation in await FileFormats.RelationsAsync(path, Path.GetFileName(path), true, cancellationToken).ConfigureAwait(false))
            {
                _ = catalog.Add(relation);
            }
        }
        else if (await FileFormats.TableAsync(path, cancellationToken).ConfigureAwait(false) is { } table)
        {
            _ = catalog.Add(table);
        }
        else
        {
            await catalog.AddDirectoryAsync(path, cancellationToken).ConfigureAwait(false);
        }

        return catalog;
    }

    /// <summary>Creates the relations of one file of a directory. A damaged file is listed as well, and tells what is wrong when it is opened.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="relative">Path relative to the directory.</param>
    /// <param name="examine">Whether the file is opened to learn more about it.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Relations.</returns>
    private static async Task<IReadOnlyList<FileRelation>> RelationsAsync(string path, string relative, bool examine, CancellationToken cancellationToken)
    {
        try
        {
            return await FileFormats.RelationsAsync(path, relative, examine, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (IsDamage(error))
        {
            var origin = new FileOrigin(FileFormats.Kind(path)!.Value, path);
            var detail = $"{FileFormats.Name(path)} · cannot be read";
            return [FileFormats.IsText(path)
                ? FileRelation.FromText(relative, detail, new(FilePattern.Literal(relative), path, string.Empty, TextOptions.Default, TextOptions.Default) { IsExamined = false }, origin)
                : FileRelation.Decoded(SqlName.Simple(FileCompression.Stem(path), "file"), detail, origin)];
        }
    }

    /// <summary>Creates the relation of a lake table in a directory. A damaged one is listed as well.</summary>
    /// <param name="directory">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The relation.</returns>
    private static async Task<FileRelation> TableAsync(string directory, CancellationToken cancellationToken)
    {
        try
        {
            return (await FileFormats.TableAsync(directory, cancellationToken).ConfigureAwait(false))!;
        }
        catch (Exception error) when (IsDamage(error))
        {
            var metadata = Path.Combine(directory, "metadata");
            return FileRelation.Decoded(SqlName.Simple(Path.GetFileName(directory), "table"), "Iceberg · cannot be read", new(FileKind.Iceberg, metadata));
        }
    }

    /// <summary>Creates the relation that reads several files as one table.</summary>
    /// <param name="options">Pattern and opened directory.</param>
    /// <param name="files">Matching files.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The relation, or null when the first file cannot be read. That file is listed as well and tells what is wrong.</returns>
    private static async Task<FileRelation?> GroupAsync(GroupOptions options, List<string> files, CancellationToken cancellationToken)
    {
        try
        {
            return await FileFormats.GroupAsync(options, files, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (IsDamage(error))
        {
            return null;
        }
    }

    /// <summary>Reports whether an error concerns a single file.</summary>
    /// <param name="error">Error.</param>
    /// <returns>Whether the other files can still be listed.</returns>
    private static bool IsDamage(Exception error) => error is FileLimitException or FormatException or InvalidDataException or IOException or NotSupportedException or UnauthorizedAccessException;

    /// <summary>Reads a text relation with other options.</summary>
    /// <param name="relation">Relation.</param>
    /// <param name="options">New options.</param>
    /// <returns>The changed relation.</returns>
    /// <exception cref="ArgumentException">The relation is not a text file.</exception>
    /// <exception cref="NotSupportedException">The options need the file to be decoded, which is not possible for a group of files.</exception>
    private static FileRelation WithText(FileRelation relation, TextOptions options)
    {
        if (relation.Text is not { } text)
        {
            throw new ArgumentException($"'{relation.Name}' is not a text file, so it has no text options.", nameof(relation));
        }

        var changed = FileRelation.FromText(relation.Name, relation.Detail, text with { Options = options, IsExamined = true }, relation.Origin);
        return changed.Open is not null && text.Grouping.Length != 0
            ? throw new NotSupportedException("Files that are read as one table must be UTF-8 text. Change the encoding of the single files instead.")
            : changed;
    }

    /// <summary>Adds the file to the description of an entry that is listed under a shorter name, because files with different formats can share it.</summary>
    /// <param name="relation">Relation.</param>
    /// <param name="relative">Path relative to the directory.</param>
    /// <returns>The relation with a description such as "Avro · orders.avro".</returns>
    private static FileRelation WithFile(FileRelation relation, string relative)
    {
        var format = FileFormats.Name(relative);
        return relation.Name == relative || !relation.Detail.StartsWith(format, StringComparison.Ordinal)
            ? relation
            : relation with { Detail = $"{format} · {relative}{relation.Detail.AsSpan(format.Length)}" };
    }

    /// <summary>Reads a JSON relation in another way.</summary>
    /// <param name="relation">Relation.</param>
    /// <param name="layout">How the objects become rows.</param>
    /// <returns>The changed relation.</returns>
    /// <exception cref="ArgumentException">The relation is not a JSON file that the engine reads.</exception>
    private static FileRelation WithJson(FileRelation relation, JsonLayout layout)
    {
        if (relation is not { Origin.Kind: FileKind.Json, Open: null })
        {
            throw new ArgumentException($"'{relation.Name}' is not a JSON file that can be read in another way.", nameof(relation));
        }

        const string columns = "_auto(";
        const string objects = "_objects(";
        const string everything = $", {FileQuery.SampleOption} = -1)";
        var source = relation.Source.Replace(objects, columns, StringComparison.Ordinal).Replace(everything, ")", StringComparison.Ordinal);
        source = layout switch
        {
            JsonLayout.Whole => source.Replace(columns, objects, StringComparison.Ordinal),
            JsonLayout.AllMembers => $"{source[..^1]}{everything}",
            _ => source,
        };
        return relation.Fresh() with { Source = source, Origin = relation.Origin with { Json = layout } };
    }

    /// <summary>Prepares an added entry for changed files.</summary>
    /// <param name="relation">Entry.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The entry with the files that its pattern matches now.</returns>
    private static async Task<FileRelation> RenewAsync(FileRelation relation, CancellationToken cancellationToken)
    {
        if (relation.Origin.Group is not { Pattern.Length: > 0 } group)
        {
            return relation.Fresh();
        }

        var (files, isListed) = FileGroup.Find(group.Pattern, group.Folder, cancellationToken);
        if (files.Count == 0)
        {
            return relation.Fresh();
        }

        var renewed = await FileGroup.CreateAsync(relation.Name, files, group with { IsListed = isListed }, cancellationToken).ConfigureAwait(false);
        renewed = renewed with { Origin = renewed.Origin with { IsAdded = true } };
        return Keep(renewed, relation);
    }

    /// <summary>Applies the choices of the user to a relation that was read again.</summary>
    /// <param name="relation">New relation.</param>
    /// <param name="before">Earlier relation.</param>
    /// <returns>The relation with the earlier options.</returns>
    private static FileRelation Keep(FileRelation relation, FileRelation before)
    {
        if (relation.Text is not null && before.Text is { } text && text.Options != text.Detected)
        {
            return WithText(relation, text.Options);
        }

        return before.Origin.Json is not JsonLayout.Members && relation is { Origin.Kind: FileKind.Json, Open: null } ? WithJson(relation, before.Origin.Json) : relation;
    }

    /// <summary>Replaces the discovered relations and keeps the ones whose files are the same.</summary>
    /// <param name="latest">Relations read now.</param>
    /// <param name="renewed">Entries that the user added, with the files of now.</param>
    private void Replace(FileCatalog latest, Dictionary<FileRelation, FileRelation> renewed)
    {
        lock (_gate)
        {
            var relations = new List<FileRelation>(latest._relations.Count);
            foreach (var relation in latest._relations)
            {
                if (!_names.TryGetValue(relation.Name, out var index) || _relations[index].Origin.IsAdded)
                {
                    relations.Add(relation);
                    continue;
                }

                var before = _relations[index];
                relations.Add(IsSame(relation, before, latest._stamps) ? before : Keep(relation, before));
            }

            var added = _relations.FindAll(static relation => relation.Origin.IsAdded);
            _relations.Clear();
            _relations.AddRange(relations);
            _stamps = latest._stamps;
            Notice = latest.Notice;
            Number();
            foreach (var relation in added)
            {
                // An entry that was added or changed meanwhile already describes the files of now.
                _ = Add(renewed.GetValueOrDefault(relation, relation));
            }
        }
    }

    /// <summary>Reports whether the files of a relation are the same as before.</summary>
    /// <param name="relation">Relation read now.</param>
    /// <param name="before">Earlier relation.</param>
    /// <param name="stamps">State of the files now.</param>
    /// <returns>Whether nothing has changed.</returns>
    private bool IsSame(FileRelation relation, FileRelation before, FileStamps stamps)
    {
        var (files, earlier) = (relation.Origin.Files, before.Origin.Files);
        return relation.Origin.Path == before.Origin.Path && relation.Detail == before.Detail
            && (files.Count == 0 ? stamps.IsSame(_stamps, relation.Origin.Path) : IsSame(files, earlier, stamps));
    }

    /// <summary>Reports whether the files of a group are the same as before.</summary>
    /// <param name="files">Files now.</param>
    /// <param name="before">Files before.</param>
    /// <param name="stamps">State of the files now.</param>
    /// <returns>Whether nothing has changed.</returns>
    private bool IsSame(IReadOnlyList<string> files, IReadOnlyList<string> before, FileStamps stamps)
    {
        if (files.Count != before.Count)
        {
            return false;
        }

        for (var index = 0; index < files.Count; index++)
        {
            if (files[index] != before[index] || !stamps.IsSame(_stamps, files[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Calculates the positions of the names after a change.</summary>
    private void Number()
    {
        _names.Clear();
        for (var index = 0; index < _relations.Count; index++)
        {
            _names[_relations[index].Name] = index;
        }
    }

    /// <summary>Replaces a relation.</summary>
    /// <param name="name">Name shown in the explorer.</param>
    /// <param name="change">Creates the new relation.</param>
    /// <exception cref="ArgumentException">There is no relation with this name.</exception>
    private void Change(string name, Func<FileRelation, FileRelation> change)
    {
        lock (_gate)
        {
            var index = _names.TryGetValue(name, out var found) ? found : throw new ArgumentException($"'{name}' does not exist.", nameof(name));
            _relations[index] = Distinct(change(_relations[index]), index);
        }
    }

    /// <summary>Gives a decoded relation a SQL name that no other relation has.</summary>
    /// <param name="relation">New relation.</param>
    /// <param name="index">Its position.</param>
    /// <returns>The relation, renamed when necessary.</returns>
    private FileRelation Distinct(FileRelation relation, int index)
    {
        if (relation.Open is null)
        {
            return relation;
        }

        var source = relation.Source;
        for (var suffix = 2; _relations.FindIndex(item => item.Open is not null && item.Source.Equals(source, StringComparison.OrdinalIgnoreCase)) is >= 0 and var used && used != index; suffix++)
        {
            source = $"{relation.Source}_{suffix.ToString(CultureInfo.InvariantCulture)}";
        }

        return relation with { Source = source, Name = relation.Name == relation.Source ? source : relation.Name };
    }

    /// <summary>Adds the files and lakehouse tables below a directory.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Completion of discovery.</returns>
    private async Task AddDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        var scan = new FileScan(path);
        scan.Run(cancellationToken);
        var examined = 0;
        foreach (var file in scan.Files)
        {
            var limit = FileFormats.IsText(file) ? DetectedFiles : CountedFiles;
            var relative = scan.Relative(file);
            foreach (var relation in await RelationsAsync(file, relative, examined < limit, cancellationToken).ConfigureAwait(false))
            {
                if (relation.Text is not { IsTable: false })
                {
                    _ = Add(WithFile(relation, relative));
                }
            }

            examined++;
        }

        foreach (var table in scan.Tables)
        {
            _ = Add(await TableAsync(table, cancellationToken).ConfigureAwait(false));
        }

        foreach (var (pattern, files, isListed) in scan.Groups())
        {
            var options = new GroupOptions { Pattern = pattern, Folder = path, IsListed = isListed };
            if (await GroupAsync(options, files, cancellationToken).ConfigureAwait(false) is { } relation)
            {
                _ = Add(relation);
            }
        }

        Notice = scan.IsPartial
            ? $"Only the first {FileScan.MaximumFiles:N0} data files are listed. Use 'Query files as one table' with a pattern to read all of them."
            : null;
    }
}
