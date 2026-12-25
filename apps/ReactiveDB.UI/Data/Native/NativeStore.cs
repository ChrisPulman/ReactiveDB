// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Native;

/// <summary>One open ReactiveDB database: a file or a database in memory.</summary>
internal sealed class NativeStore : IAsyncDisposable
{
    /// <summary>Message shown when a read-only database would change.</summary>
    private const string ReadOnlyRefusal = "This database is open read-only, so it cannot be changed. Choose 'Allow changes' in its menu to make changes.";

    /// <summary>Loads the spatial functions, which a database forgets when it is closed.</summary>
    private const string LoadSql = "LOAD spatial";

    /// <summary>Name of an extension to load, or null.</summary>
    private readonly string? _extension;

    /// <summary>Guards the folder that the statements of the database use.</summary>
    private readonly Lock _folderGate = new();

    /// <summary>Folder that the user has chosen, or null.</summary>
    private string? _workingFolder;

    /// <summary>Whether a single statement uses another folder now.</summary>
    private bool _isFolderLent;

    /// <summary>Database in memory, or null for a file and after closing.</summary>
    private Database? _memory;

    /// <summary>Guards the creation of the undo log.</summary>
    private object? _undoGate;

    /// <summary>Changes that can be undone, or null before the first change.</summary>
    private UndoLog? _undo;

    /// <summary>Whether the spatial functions of a database in memory are loaded.</summary>
    private bool _isLoaded;

    /// <summary>Initializes a new instance of the <see cref="NativeStore"/> class.</summary>
    /// <param name="memory">Database in memory.</param>
    /// <param name="extension">Name of an extension to load, or null.</param>
    private NativeStore(Database memory, string? extension = null)
    {
        _extension = extension;
        _memory = memory;
        _workingFolder = memory.FileTransferRoot;
    }

    /// <summary>Initializes a new instance of the <see cref="NativeStore"/> class.</summary>
    /// <param name="file">Open database file.</param>
    /// <param name="schema">Schema that opened the file.</param>
    /// <param name="tables">Tables created by a .NET application.</param>
    /// <param name="path">Full path.</param>
    private NativeStore(DatabaseFile file, DatabaseSchema schema, IReadOnlyList<ApplicationTable> tables, string path)
    {
        File = file;
        Schema = schema;
        ApplicationTables = tables;
        Path = path;
        _workingFolder = file.FileTransferRoot;
    }

    /// <summary>Gets what is disposed after the database was closed, such as a temporary copy, or null.</summary>
    internal IDisposable? Owned { get; private set; }

    /// <summary>Gets the open file, or null for a database in memory and after closing.</summary>
    internal DatabaseFile? File { get; private set; }

    /// <summary>Gets the full path, or null for a database in memory.</summary>
    internal string? Path { get; }

    /// <summary>Gets the schema that opened the file. Backup, integrity check and restore need the same one.</summary>
    internal DatabaseSchema Schema { get; } = new();

    /// <summary>Gets the tables created by a .NET application.</summary>
    internal IReadOnlyList<ApplicationTable> ApplicationTables { get; } = [];

    /// <summary>Gets a value indicating whether every change is refused.</summary>
    internal bool IsReadOnly => Writer.Refusal is not null;

    /// <summary>Gets the lock taken by everything that writes to this database.</summary>
    internal NativeWriter Writer { get; } = new();

    /// <summary>Gets the changes made by this application that can be undone.</summary>
    internal UndoLog Undo => LazyInitializer.EnsureInitialized(ref _undo, ref _undoGate, () => new(() => Current, WriteAsync, SqlDialects.Native, TimeProvider.System));

    /// <summary>Gets the pinned states.</summary>
    internal SnapshotPins Pins { get; } = new(TimeProvider.System);

    /// <summary>Gets the current state.</summary>
    internal DatabaseSnapshot Current => File?.Current ?? Memory.Current;

    /// <summary>Gets the database as an executor of single statements.</summary>
    internal ISqlReturningExecutor Executor => (ISqlReturningExecutor?)File ?? Memory;

    /// <summary>Gets or sets the only directory that SQL can read and write, or null for none.</summary>
    internal string? WorkingFolder
    {
        get => _workingFolder;
        set
        {
            // A database checks the folder and completes its path.
            var folder = new Database { FileTransferRoot = value }.FileTransferRoot;
            lock (_folderGate)
            {
                if (!_isFolderLent)
                {
                    Grant(folder);
                }

                _workingFolder = folder;
            }
        }
    }

    /// <summary>Gets the open database in memory.</summary>
    /// <exception cref="ObjectDisposedException">The database was closed.</exception>
    private Database Memory => _memory ?? throw new ObjectDisposedException(Path, "This database was closed.");

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Writer.DisposeAsync().ConfigureAwait(false);
        _undo?.Dispose();
        Pins.Clear();
        if (File is { } file)
        {
            await file.DisposeAsync().ConfigureAwait(false);
        }

        // Menus, recycled rows and other small objects can know a closed source for a long time. They must not keep its rows in memory.
        File = null;
        _memory = null;
        _workingFolder = null;
        Owned?.Dispose();
    }

    /// <summary>Opens a database file, optionally writing its first checkpoint so that a new file exists at once.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="options">How to open it.</param>
    /// <param name="cancellationToken">Stops recovery.</param>
    /// <returns>The open database.</returns>
    /// <exception cref="IOException">A new database would replace an existing file.</exception>
    /// <exception cref="FileNotFoundException">The database does not exist.</exception>
    internal static async Task<NativeStore> OpenAsync(string path, NativeOpenOptions options, CancellationToken cancellationToken)
    {
        var full = System.IO.Path.GetFullPath(path);
        var exists = System.IO.File.Exists(full) || Directory.Exists($"{full}.wal");
        if (options.Create && exists)
        {
            throw new IOException($"'{System.IO.Path.GetFileName(full)}' already exists. Open it instead, or choose another name.");
        }

        if (!options.Create && !exists)
        {
            throw new FileNotFoundException($"'{full}' does not exist.", full);
        }

        var (file, schema, tables) = await new ApplicationTables(full, options.AskKey).OpenAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (options.Create)
            {
                _ = await file.WriteAsync(static (_, _) => ValueTask.CompletedTask, cancellationToken).ConfigureAwait(false);
            }

            _ = await file.ExecuteSqlAsync(LoadSql, cancellationToken).ConfigureAwait(false);
            file.FileTransferRoot = Root(full);
            var store = new NativeStore(file, schema, tables, full);
            store.SetReadOnly(options.IsReadOnly);
            store.Owned = options.Owned;
            return store;
        }
        catch
        {
            await file.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Creates an empty database in memory.</summary>
    /// <param name="root">Directory available to file queries, or null.</param>
    /// <returns>The open database.</returns>
    internal static NativeStore CreateMemory(string? root) => new(new Database { FileTransferRoot = root });

    /// <summary>Creates an empty database in memory whose statements can use the functions of an extension.</summary>
    /// <param name="extension">Functions that return rows.</param>
    /// <param name="name">Name of the extension.</param>
    /// <returns>The open database.</returns>
    internal static NativeStore CreateMemory(ApplicationTableExtension extension, string name) => new(new Database([], [extension]), name);

    /// <summary>Selects the directory that SQL file functions can use beside a database.</summary>
    /// <param name="path">Full file path.</param>
    /// <returns>The containing directory, or null when it is a drive root.</returns>
    internal static string? Root(string path)
    {
        var directory = System.IO.Path.GetDirectoryName(path);
        return directory is null || System.IO.Path.GetPathRoot(directory) == directory ? null : directory;
    }

    /// <summary>Starts or stops refusing every change.</summary>
    /// <param name="isReadOnly">Whether changes are refused.</param>
    internal void SetReadOnly(bool isReadOnly) => Writer.Refusal = isReadOnly ? ReadOnlyRefusal : null;

    /// <summary>Creates a connection with its own current schema. Disposing it leaves the database open.</summary>
    /// <param name="cancellationToken">Stops loading the functions of a database in memory.</param>
    /// <returns>The connection.</returns>
    internal async ValueTask<DatabaseConnection> ConnectAsync(CancellationToken cancellationToken)
    {
        if (File is { } file)
        {
            return new(file);
        }

        if (!_isLoaded)
        {
            _ = await Memory.ExecuteSqlAsync(LoadSql, cancellationToken).ConfigureAwait(false);
            if (_extension is { } extension)
            {
                _ = await Memory.ExecuteSqlAsync($"LOAD {extension}", cancellationToken).ConfigureAwait(false);
            }

            _isLoaded = true;
        }

        return new(Memory);
    }

    /// <summary>Attaches this database to the connection of another one.</summary>
    /// <param name="connection">Connection of the other database.</param>
    /// <param name="alias">Name used in SQL.</param>
    /// <param name="readOnly">Whether the connection cannot change this database.</param>
    /// <param name="cancellationToken">Stops the change.</param>
    /// <returns>Completion of the change.</returns>
    internal ValueTask AttachToAsync(DatabaseConnection connection, string alias, bool readOnly, CancellationToken cancellationToken) => File is { } file
        ? connection.AttachAsync(alias, file, readOnly, cancellationToken)
        : connection.AttachAsync(alias, Memory, readOnly, cancellationToken);

    /// <summary>Runs an atomic script, which can use savepoints but no queries.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="cancellationToken">Undoes the script.</param>
    /// <returns>The number of changed rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<long> BatchAsync(string sql, CancellationToken cancellationToken) => Writer.RunAsync(
        token => File is { } file ? file.ExecuteBatchAsync(sql, token) : Memory.ExecuteBatchAsync(sql, token),
        cancellationToken);

    /// <summary>Runs one statement that reads or writes files in another folder. Queries of other tabs keep the folder that the user has chosen.</summary>
    /// <param name="folder">Folder that only this statement uses.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="cancellationToken">Undoes the statement.</param>
    /// <returns>The number of changed or written rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<long> RunInFolderAsync(string folder, string sql, CancellationToken cancellationToken) =>
        Writer.RunAsync(token => RunLentAsync(folder, sql, token), cancellationToken);

    /// <summary>Runs one transaction alone and repeats it when a writer outside the interface commits first.</summary>
    /// <param name="write">Changes to stage.</param>
    /// <param name="cancellationToken">Undoes the changes.</param>
    /// <returns>The committed version.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<long> WriteAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken cancellationToken) =>
        Writer.RunAsync(token => CommitAsync(write, token), cancellationToken);

    /// <summary>Runs one transaction without taking the lock. The caller holds it.</summary>
    /// <param name="write">Changes to stage.</param>
    /// <param name="cancellationToken">Undoes the changes.</param>
    /// <returns>The committed version.</returns>
    internal ValueTask<long> CommitAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken cancellationToken) =>
        File?.WriteAsync(write, cancellationToken) ?? Memory.WriteAsync(write, cancellationToken);

    /// <summary>Refuses to change a table that a .NET application created, because only the application knows how its rows are stored.</summary>
    /// <param name="table">Table that would change, or null.</param>
    /// <exception cref="InvalidOperationException">An application created the table.</exception>
    internal void CheckChangeable(string? table)
    {
        if (table is not null && IsApplicationTable(table))
        {
            throw new InvalidOperationException($"'{table}' was created by a .NET application and can only be read here. Copy its rows to a new table to change them.");
        }
    }

    /// <summary>Recognizes a table created by a .NET application.</summary>
    /// <param name="name">Table in the main schema.</param>
    /// <returns>Whether its rows are not ordinary SQL rows.</returns>
    internal bool IsApplicationTable(string name)
    {
        foreach (var table in ApplicationTables)
        {
            if (table.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Streams committed states.</summary>
    /// <param name="cancellationToken">Stops the stream.</param>
    /// <returns>The current state and later ones.</returns>
    internal IAsyncEnumerable<DatabaseSnapshot> WatchAsync(CancellationToken cancellationToken) =>
        File?.WatchAsync(cancellationToken) ?? Memory.WatchAsync(cancellationToken);

    /// <summary>Runs one statement in another folder. The caller holds the lock of the writers, so no other statement that uses files runs meanwhile.</summary>
    /// <param name="folder">Folder that only this statement uses.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="cancellationToken">Undoes the statement.</param>
    /// <returns>The number of changed or written rows.</returns>
    private async ValueTask<long> RunLentAsync(string folder, string sql, CancellationToken cancellationToken)
    {
        lock (_folderGate)
        {
            Grant(folder);
            _isFolderLent = true;
        }

        try
        {
            return await Executor.ExecuteSqlAsync(sql, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_folderGate)
            {
                // Somebody can have deleted the folder meanwhile.
                _isFolderLent = false;
                Grant(Directory.Exists(_workingFolder) ? _workingFolder : null);
            }
        }
    }

    /// <summary>Tells the database which folder its statements can use.</summary>
    /// <param name="folder">Existing folder, or null for none.</param>
    private void Grant(string? folder)
    {
        if (File is { } file)
        {
            file.FileTransferRoot = folder;
        }
        else
        {
            Memory.FileTransferRoot = folder;
        }
    }
}
