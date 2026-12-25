// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.State.Sources;

/// <summary>Remembers facts about database files and saved connections in a file of its own. Call its members from the interface thread.</summary>
internal sealed class SourceMemory
{
    /// <summary>File name beside the preferences.</summary>
    private const string FileName = "sources.json";

    /// <summary>Database files remembered.</summary>
    private const int FileCount = 200;

    /// <summary>File, or null to keep everything in memory.</summary>
    private readonly ProfileFile<SourceFile>? _file;

    /// <summary>Remembered facts.</summary>
    private SourceFile _content;

    /// <summary>Latest write, chained so that writes never overlap.</summary>
    private Task _saving = Task.CompletedTask;

    /// <summary>Initializes a new instance of the <see cref="SourceMemory"/> class.</summary>
    /// <param name="folder">Folder of the preferences, or null to keep everything in memory.</param>
    internal SourceMemory(string? folder)
    {
        _file = folder is null ? null : new(Path.Combine(folder, FileName), Parse, static content => JsonSerializer.SerializeToUtf8Bytes(content, SourceFileJson.Default.SourceFile));
        _content = _file?.TryRead(out var content) is true && content is not null ? content : SourceFile.Empty;
    }

    /// <summary>Gets or sets the action that learns about every write, so that the application waits for it before it ends.</summary>
    internal Action<Task>? Saving { get; set; }

    /// <summary>Gets the saved connections in the order of their names.</summary>
    internal IReadOnlyList<SavedConnection> Connections => _content.Connections;

    /// <summary>Gets what is known about a database file.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The facts, which are empty for an unknown file.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SourceRecord Find(string path) => Find(_content.Files, path);

    /// <summary>Changes what is known about a database file.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="change">Creates the new facts from the present ones.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Update(string path, Func<SourceRecord, SourceRecord> change) => Store(content => content with { Files = Change(content.Files, path, change) });

    /// <summary>Reads what other windows have saved since the start.</summary>
    internal void Refresh()
    {
        if (_saving.IsCompleted && _file?.TryRead(out var content) is true && content is not null)
        {
            _content = content;
        }
    }

    /// <summary>Finds a saved connection by its name.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The connection, or null.</returns>
    internal SavedConnection? FindConnection(string name)
    {
        foreach (var connection in _content.Connections)
        {
            if (connection.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return connection;
            }
        }

        return null;
    }

    /// <summary>Saves a connection under its name.</summary>
    /// <param name="connection">Connection without a password.</param>
    /// <param name="previous">Name that it replaces, or null.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void SaveConnection(SavedConnection connection, string? previous) => Store(content =>
    {
        var connections = Without(content, connection.Name);
        _ = connections.RemoveAll(item => item.Name.Equals(previous, StringComparison.OrdinalIgnoreCase));
        connections.Add(connection);
        connections.Sort(static (left, right) => string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase));
        return content with { Connections = connections };
    });

    /// <summary>Forgets a saved connection.</summary>
    /// <param name="name">Name.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void RemoveConnection(string name) => Store(content => content with { Connections = Without(content, name) });

    /// <summary>Waits for pending writes.</summary>
    /// <returns>Completion of the writes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task FlushAsync() => _saving;

    /// <summary>Compares paths as the file system does.</summary>
    /// <param name="left">First path.</param>
    /// <param name="right">Second path.</param>
    /// <returns>Whether they name the same file.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsSame(string left, string right) => left.Equals(right, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    /// <summary>Finds what is known about a database file.</summary>
    /// <param name="files">Known files.</param>
    /// <param name="path">Full path.</param>
    /// <returns>The facts, which are empty for an unknown file.</returns>
    private static SourceRecord Find(IReadOnlyList<SourceRecord> files, string path)
    {
        foreach (var file in files)
        {
            if (IsSame(file.Path, path))
            {
                return file;
            }
        }

        return new(path);
    }

    /// <summary>Puts a file with changed facts before the others.</summary>
    /// <param name="files">Known files.</param>
    /// <param name="path">Full path.</param>
    /// <param name="change">Creates the new facts from the present ones.</param>
    /// <returns>The new list, without the file when nothing is known about it any more.</returns>
    private static List<SourceRecord> Change(IReadOnlyList<SourceRecord> files, string path, Func<SourceRecord, SourceRecord> change)
    {
        var changed = change(Find(files, path));
        var result = new List<SourceRecord>(files.Count + 1);
        if (!changed.IsEmpty)
        {
            result.Add(changed);
        }

        foreach (var file in files)
        {
            if (result.Count < FileCount && !IsSame(file.Path, path))
            {
                result.Add(file);
            }
        }

        return result;
    }

    /// <summary>Copies the connections without one of them.</summary>
    /// <param name="content">Connections.</param>
    /// <param name="name">Name to leave out.</param>
    /// <returns>The other connections.</returns>
    private static List<SavedConnection> Without(SourceFile content, string name)
    {
        var connections = new List<SavedConnection>(content.Connections);
        _ = connections.RemoveAll(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return connections;
    }

    /// <summary>Reads the content of the file.</summary>
    /// <param name="json">Content.</param>
    /// <returns>Connections and facts.</returns>
    private static SourceFile Parse(byte[] json)
    {
        // Without this file, questions are asked again and saved connections must be entered again.
        var content = JsonSerializer.Deserialize(json, SourceFileJson.Default.SourceFile) ?? SourceFile.Empty;
        return new(
            StoredEntries.Complete(content.Files, static file => file.Path is not null)
                .ConvertAll(static file => file.Attachments is { } attachments
                    ? file with { Attachments = StoredEntries.Complete(attachments, static item => item is { Alias: not null, Path: not null }) }
                    : file),
            StoredEntries.Complete(
                content.Connections,
                static item => item is { Name.Length: > 0, Adapter: not null, Host: not null, Database: not null, User: not null, Extra: not null, Authority: not null }));
    }

    /// <summary>Changes the file after the previous write. Another window can have changed it since it was read, so the change is applied to its present content.</summary>
    /// <param name="previous">Earlier write.</param>
    /// <param name="file">File.</param>
    /// <param name="change">Change.</param>
    /// <param name="content">Content after the change when there is no file yet.</param>
    /// <returns>Completion of the write.</returns>
    private static async Task WriteAsync(Task previous, ProfileFile<SourceFile> file, Func<SourceFile, SourceFile> change, SourceFile content)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            _ = await file.ChangeAsync(change, content).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The facts still apply to this run when the profile is read only.
            System.Diagnostics.Trace.TraceWarning($"Remembered sources were not saved: {error.Message}");
        }
    }

    /// <summary>Applies a change at once and writes it in the background.</summary>
    /// <param name="change">Creates the new content from the present one, and can run twice.</param>
    private void Store(Func<SourceFile, SourceFile> change)
    {
        _content = change(_content);
        if (_file is null)
        {
            return;
        }

        _saving = WriteAsync(_saving, _file, change, _content);
        Saving?.Invoke(_saving);
    }
}
