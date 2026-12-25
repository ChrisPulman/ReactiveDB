// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>The files of an import and the tables inside them.</summary>
internal sealed class ImportSource : IAsyncDisposable
{
    /// <summary>Most files of a folder that are examined.</summary>
    private const int MaximumFiles = 200;

    /// <summary>Text between the format and the sheet in the description of a worksheet.</summary>
    private const string SheetMark = "Excel · ";

    /// <summary>Extensions of the formats that write dates as text.</summary>
    private static readonly string[] JsonExtensions = [".json", ".jsonl", ".ndjson"];

    /// <summary>Sessions that decode the files.</summary>
    private readonly List<FileSession> _sessions = [];

    /// <summary>Selectable rows.</summary>
    private readonly List<ImportItem> _items = [];

    /// <summary>Items by the extension of their files.</summary>
    private readonly OrderedDictionary<string, List<ImportItem>> _groups = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Number of files that were opened.</summary>
    private int _files;

    /// <summary>Initializes a new instance of the <see cref="ImportSource"/> class.</summary>
    /// <param name="name">Name of the file, folder or selection.</param>
    private ImportSource(string name) => Name = name;

    /// <summary>Gets the name of the file, folder or selection.</summary>
    internal string Name { get; }

    /// <summary>Gets the selectable rows.</summary>
    internal IReadOnlyList<ImportItem> Items => _items;

    /// <summary>Gets a remark about files that are not listed, or an empty string.</summary>
    internal string Notice { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }

        _sessions.Clear();
    }

    /// <summary>Opens files and folders.</summary>
    /// <param name="paths">Paths.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The source.</returns>
    /// <exception cref="InputException">Nothing can be imported.</exception>
    internal static async Task<ImportSource> OpenAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        var source = new ImportSource(paths.Count == 1 ? Path.GetFileName(Path.TrimEndingDirectorySeparator(paths[0])) : StatusText.Count(paths.Count, "file"));
        try
        {
            foreach (var path in paths)
            {
                await source.AddAsync(Path.GetFullPath(path), cancellationToken).ConfigureAwait(false);
            }

            source.Combine();
            return source._items.Count == 0 ? throw new InputException($"'{source.Name}' contains no data files that can be imported.") : source;
        }
        catch
        {
            await source.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Recognizes JSON files.</summary>
    /// <param name="path">File path.</param>
    /// <returns>Whether the extension belongs to JSON.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsJson(string path) => Array.Exists(JsonExtensions, extension => extension.Equals(FileCompression.DataExtension(path), StringComparison.OrdinalIgnoreCase));

    /// <summary>Reports whether the application removes the compression of a file itself.</summary>
    /// <param name="path">File path.</param>
    /// <returns>Whether the plain data can be read.</returns>
    private static bool CanOpen(string path) => NativeMaintenance.HasZstandard || FileCompression.Method(path) is not QueryCompression.Zstandard;

    /// <summary>Reads from a file that a session decodes, and explains damaged content.</summary>
    /// <typeparam name="T">Type of the answer.</typeparam>
    /// <param name="path">Full path.</param>
    /// <param name="read">Reads from the file.</param>
    /// <returns>Answer.</returns>
    /// <exception cref="InputException">The content does not belong to the extension.</exception>
    private static async Task<T> ReadAsync<T>(string path, Func<Task<T>> read)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or EndOfStreamException)
        {
            throw new InputException($"{Path.GetFileName(path)} is damaged, or it is not a {FileCompression.DataExtension(path)} file. {error.Message}");
        }
    }

    /// <summary>Describes the rows that a session decodes.</summary>
    /// <param name="session">Opened file.</param>
    /// <param name="relation">Sheet, member or whole file.</param>
    /// <param name="path">Full path.</param>
    /// <returns>Item.</returns>
    private static ImportItem CreateItem(FileSession session, CatalogItem relation, string path)
    {
        var detail = relation.Detail ?? string.Empty;
        var isWorkbook = detail.StartsWith(SheetMark, StringComparison.Ordinal);
        var sheet = isWorkbook && !detail.Contains('!', StringComparison.Ordinal) ? detail[SheetMark.Length..] : null;
        var isJson = IsJson(path);
        return new(relation.Name, detail, async (reading, token) =>
        {
            if (sheet is not null && reading.Range.Length != 0)
            {
                return await RangeAsync(path, sheet, reading.Range, token).ConfigureAwait(false);
            }

            var raw = await ReadAsync(
                path,
                async () => await RawRows.FromAsync(await TransferSource.FromRelationAsync(session, relation, token).ConfigureAwait(false), token).ConfigureAwait(false)).ConfigureAwait(false);
            return raw with { HasTextDates = isJson, IsWorkbook = isWorkbook };
        }) { HasRange = sheet is not null, IsPart = isWorkbook && sheet is null };
    }

    /// <summary>Reads a range of a worksheet.</summary>
    /// <param name="path">Path of the workbook.</param>
    /// <param name="sheet">Name of the sheet.</param>
    /// <param name="range">Range of cells.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    /// <exception cref="InputException">The range is not valid.</exception>
    private static async Task<RawRows> RangeAsync(string path, string sheet, string range, CancellationToken cancellationToken)
    {
        var names = new ColumnNames();
        try
        {
            var rows = await TransferSource.FromAsync(sheet, names, token => ValuesAsync(names, ExcelRows.ReadAsync(path, sheet, range, token), token), cancellationToken).ConfigureAwait(false);
            return await RawRows.FromAsync(rows, cancellationToken).ConfigureAwait(false) with { IsWorkbook = true };
        }
        catch (ArgumentException)
        {
            throw new InputException($"'{range}' is not a range of cells. Enter the first and the last cell, such as B3:F200.");
        }
    }

    /// <summary>Turns named values into rows.</summary>
    /// <param name="names">Receives the names in the order of their appearance.</param>
    /// <param name="rows">Named values.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<object?[]> ValuesAsync(
        ColumnNames names,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            // Cells keep their order, and only the number of cells can grow.
            if (row.Count > names.Current.Length)
            {
                names.Set([.. row.Keys]);
            }

            yield return [.. row.Values];
        }
    }

    /// <summary>Adds a file, or the files of a folder.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the work.</returns>
    /// <exception cref="InputException">The path is missing or is a database.</exception>
    private async Task AddAsync(string path, CancellationToken cancellationToken)
    {
        if (Directory.Exists(path) && !FileFormats.IsTable(path))
        {
            var files = Array.FindAll(Directory.GetFiles(path), FileFormats.IsSupported);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            Notice = files.Length > MaximumFiles ? $"The folder has {files.Length:N0} data files. The first {MaximumFiles:N0} are listed." : string.Empty;
            foreach (var file in files.AsMemory(0, Math.Min(files.Length, MaximumFiles)).ToArray())
            {
                try
                {
                    await AddFileAsync(file, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception error) when (error is not OperationCanceledException && files.Length > 1)
                {
                    // One damaged file must not hide the others of the folder.
                    Notice = $"{Notice} {Path.GetFileName(file)} is left out. {ErrorText.For(error)}".TrimStart();
                }
            }

            return;
        }

        if (!Path.Exists(path))
        {
            throw new InputException($"'{path}' does not exist.");
        }

        var extension = Path.GetExtension(path);
        if (extension.Equals(SourceFactory.DatabaseExtension, StringComparison.OrdinalIgnoreCase) || SourceFactory.SqliteExtensions.Contains(extension))
        {
            throw new InputException($"'{Path.GetFileName(path)}' is a database. Open it, and use \"Copy to…\" on its tables.");
        }

        await AddFileAsync(path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Adds the rows of one file.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the work.</returns>
    private async Task AddFileAsync(string path, CancellationToken cancellationToken)
    {
        _files++;
        var group = Group(path);
        if (FileFormats.IsText(path) && CanOpen(path))
        {
            var detected = await TextSniffer.DetectAsync(path, cancellationToken).ConfigureAwait(false);
            group.Add(new(Path.GetFileName(path), "Text", (reading, token) => TextRows.OpenAsync(path, reading.Text ?? detected.Options, token)) { Text = detected.Options });
            return;
        }

        if (IsJson(path) && CanOpen(path))
        {
            var detail = FileCompression.DataExtension(path).Equals(JsonExtensions[0], StringComparison.OrdinalIgnoreCase) ? "JSON" : "JSON Lines";
            group.Add(new(Path.GetFileName(path), detail, (_, token) => JsonRows.OpenAsync(path, token)));
            return;
        }

        var session = await ReadAsync(path, () => FileSession.OpenAsync(path, cancellationToken)).ConfigureAwait(false);
        _sessions.Add(session);
        await foreach (var relation in session.BrowseAsync(null, cancellationToken).ConfigureAwait(false))
        {
            if (relation.IsRelation)
            {
                group.Add(CreateItem(session, relation, path));
            }
        }
    }

    /// <summary>Finds the items of one format.</summary>
    /// <param name="path">Path of a file.</param>
    /// <returns>Items, which can be empty.</returns>
    private List<ImportItem> Group(string path)
    {
        var extension = FileCompression.DataExtension(path);
        if (_groups.TryGetValue(extension, out var group))
        {
            return group;
        }

        group = [];
        _groups.Add(extension, group);
        return group;
    }

    /// <summary>
    /// Lists the items, and offers items of the same format as one table. Several files are combined first. The sheets of one workbook seldom belong together,
    /// so its first sheet comes first. Tables of a sheet are not combined, because the sheet contains their rows already.
    /// </summary>
    private void Combine()
    {
        foreach (var (extension, group) in _groups)
        {
            var parts = group.FindAll(static item => !item.IsPart).ToArray();
            var first = _items.Count;
            _items.AddRange(group);
            if (parts.Length > 1)
            {
                _items.Insert(_files > 1 ? first : _items.Count, new($"All {parts.Length:N0} together ({extension})", "One table", async (reading, token) =>
                {
                    var rows = new RawRows[parts.Length];
                    for (var index = 0; index < rows.Length; index++)
                    {
                        rows[index] = await parts[index].OpenAsync(reading, token).ConfigureAwait(false);
                    }

                    return RawRows.Combine(Path.GetFileNameWithoutExtension(Name), rows);
                }) { Text = parts[0].Text });
            }
        }
    }
}
