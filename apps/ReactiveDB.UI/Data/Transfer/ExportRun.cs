// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Writes files completely before any of them replaces an earlier one, so that failures and cancellation change nothing.</summary>
internal sealed class ExportRun
{
    /// <summary>Rows between two progress reports.</summary>
    private const int ReportRows = 1000;

    /// <summary>Format of every file.</summary>
    private readonly ExportFormat _format;

    /// <summary>Options of every file.</summary>
    private readonly ExportOptions _options;

    /// <summary>Receives the number of rows.</summary>
    private readonly IProgress<WorkProgress> _progress;

    /// <summary>Finished files with their temporary and final paths and remarks.</summary>
    private readonly List<(string Temporary, string Path, string? Note)> _files = [];

    /// <summary>Rows in finished files.</summary>
    private long _rows;

    /// <summary>Rows in the current file.</summary>
    private long _written;

    /// <summary>Initializes a new instance of the <see cref="ExportRun"/> class.</summary>
    /// <param name="format">Format of every file.</param>
    /// <param name="options">Options of every file.</param>
    /// <param name="progress">Receives the number of rows.</param>
    private ExportRun(ExportFormat format, ExportOptions options, IProgress<WorkProgress> progress)
    {
        _format = format;
        _options = options;
        _progress = progress;
    }

    /// <summary>Writes files.</summary>
    /// <param name="format">Format of every file.</param>
    /// <param name="options">Options of every file.</param>
    /// <param name="files">Files with their tables.</param>
    /// <param name="replaces">Whether existing files can be replaced.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="IOException">A file exists and must be kept.</exception>
    internal static async Task<ExportResult> SaveAsync(
        ExportFormat format,
        ExportOptions options,
        IReadOnlyList<ExportFile> files,
        bool replaces,
        IProgress<WorkProgress> progress,
        CancellationToken cancellationToken)
    {
        var run = new ExportRun(format, options, progress);
        try
        {
            foreach (var file in files)
            {
                await run.WriteAsync(file, replaces, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return run.Finish(replaces);
        }
        finally
        {
            run.Discard(0);
        }
    }

    /// <summary>Compresses a stream.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="compression">Compression, or null.</param>
    /// <returns>Stream that accepts the uncompressed bytes and closes the destination.</returns>
    /// <exception cref="NotSupportedException">The compression is not available.</exception>
    internal static Stream Compress(Stream stream, QueryCompression? compression) => compression switch
    {
        null => stream,
        QueryCompression.GZip => new GZipStream(stream, CompressionLevel.Optimal),
#if NET11_0_OR_GREATER
        QueryCompression.Zstandard => new ZstandardStream(stream, CompressionLevel.Optimal),
#endif
        _ => throw new NotSupportedException($"{compression} compression is not available here. Choose gzip."),
    };

    /// <summary>Names one part of a file.</summary>
    /// <param name="path">Path of the whole file.</param>
    /// <param name="number">Number of the part, starting with one.</param>
    /// <returns>Path of the part.</returns>
    internal static string PartPath(string path, int number)
    {
        var name = Path.GetFileName(path);
        var stem = Files.FileCompression.Stem(path);
        return Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{stem}-{number:000}{name[stem.Length..]}"));
    }

    /// <summary>Tells that a file exists.</summary>
    /// <param name="path">Path.</param>
    /// <returns>The error.</returns>
    private static InputException Exists(string path) => new($"'{Path.GetFileName(path)}' already exists. Select \"Replace existing files\" to overwrite it, or choose another name.");

    /// <summary>Learns from a row that did not fit.</summary>
    /// <param name="tables">Tables of the current file.</param>
    /// <param name="restart">What was learned.</param>
    /// <exception cref="FormatException">The rows cannot be read again.</exception>
    private static void Learn(TransferRows[] tables, RestartException restart)
    {
        for (var index = 0; index < tables.Length; index++)
        {
            if (index != restart.Table)
            {
                continue;
            }

            tables[index] = tables[index].CanRestart ? restart.Change(tables[index]) : throw new FormatException(restart.Message, restart);
        }
    }

    /// <summary>Writes one file, or several when it is divided, and starts again when a later row changes the columns.</summary>
    /// <param name="file">File with its tables.</param>
    /// <param name="replaces">Whether an existing file can be replaced.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Work that completes when the temporary files are complete.</returns>
    private async Task WriteAsync(ExportFile file, bool replaces, CancellationToken cancellationToken)
    {
        if (!replaces && File.Exists(file.Path))
        {
            throw Exists(file.Path);
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file.Path))!);
        var tables = new TransferRows[file.Tables.Count];
        for (var index = 0; index < tables.Length; index++)
        {
            tables[index] = await file.Tables[index](cancellationToken).ConfigureAwait(false) with { Index = index };
        }

        var finished = _files.Count;
        while (true)
        {
            try
            {
                _written = 0;
                await (tables.Length == 1 && _options.PartRows != 0 ? DivideAsync(file.Path, tables[0], cancellationToken) : SaveAsync(file.Path, tables, cancellationToken))
                    .ConfigureAwait(false);
                _rows += _written;
                return;
            }
            catch (RestartException restart)
            {
                Learn(tables, restart);
                Discard(finished);
            }
        }
    }

    /// <summary>Writes one table to files with a limited number of rows.</summary>
    /// <param name="path">Path of the whole file.</param>
    /// <param name="rows">Table.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Work that completes when the temporary files are complete.</returns>
    private async Task DivideAsync(string path, TransferRows rows, CancellationToken cancellationToken)
    {
        var cursor = rows.Open(cancellationToken).GetAsyncEnumerator(cancellationToken);
        await using var closing = cursor.ConfigureAwait(false);
        var parts = new RowParts(cursor, _options.PartRows);
        await parts.StartAsync().ConfigureAwait(false);
        var number = 0;
        do
        {
            number++;
            await SaveAsync(number == 1 && !parts.HasMore ? path : PartPath(path, number), [rows with { Open = parts.NextAsync }], cancellationToken).ConfigureAwait(false);
        }
        while (parts.HasMore);

        if (number == 1)
        {
            _files[^1] = _files[^1] with { Path = path };
        }
    }

    /// <summary>Writes one temporary file.</summary>
    /// <param name="path">Final path.</param>
    /// <param name="tables">Tables of the file.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Work that completes when the temporary file is complete.</returns>
    private async Task SaveAsync(string path, TransferRows[] tables, CancellationToken cancellationToken)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        _files.Add((temporary, path, null));
        var counted = Array.ConvertAll(tables, rows => rows with { Open = token => CountAsync(rows, token) });
        var target = AtomicFile.CreateLike(temporary, path);
        await using var closing = target.ConfigureAwait(false);
        var stream = Compress(target, _format.Uses(ExportSettings.Compression) ? _options.Compression : null);
        await using var finishing = stream.ConfigureAwait(false);
        var note = await _format.WriteAsync(counted, _options, stream, cancellationToken).ConfigureAwait(false);
        _files[^1] = _files[^1] with { Note = note };

        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Counts rows on their way to a file.</summary>
    /// <param name="rows">Table.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The same rows.</returns>
    private async IAsyncEnumerable<object?[]> CountAsync(TransferRows rows, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in rows.Open(cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _written++;
            if (_written % ReportRows == 0)
            {
                _progress.Report(WorkProgress.Rows(_rows + _written, rows.Count is { } count && _format.Uses(ExportSettings.SeveralTables) is false ? _rows + count : null));
            }

            yield return row;
        }
    }

    /// <summary>Moves the complete files to their final paths.</summary>
    /// <param name="replaces">Whether existing files can be replaced.</param>
    /// <returns>What was written.</returns>
    private ExportResult Finish(bool replaces)
    {
        foreach (var (_, path, _) in _files)
        {
            if (!replaces && File.Exists(path))
            {
                throw Exists(path);
            }
        }

        long bytes = 0;
        var notes = new List<string>();
        var paths = new string[_files.Count];
        for (var index = 0; index < paths.Length; index++)
        {
            var (temporary, path, note) = _files[index];
            if (note is not null)
            {
                notes.Add(_files.Count == 1 ? note : $"{Path.GetFileName(path)}: {note}");
            }

            bytes += new FileInfo(temporary).Length;
            if (replaces)
            {
                AtomicFile.Replace(temporary, AtomicFile.Resolve(path));
            }
            else
            {
                File.Move(temporary, path);
            }

            paths[index] = path;
        }

        return new(paths, _rows, bytes, notes);
    }

    /// <summary>Removes temporary files that remain.</summary>
    /// <param name="first">Position of the first file to remove.</param>
    private void Discard(int first)
    {
        for (var index = first; index < _files.Count; index++)
        {
            File.Delete(_files[index].Temporary);
        }

        _files.RemoveRange(first, _files.Count - first);
    }
}
