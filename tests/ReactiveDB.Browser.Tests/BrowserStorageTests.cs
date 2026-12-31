// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.Browser;

namespace ReactiveDB.Browser.Tests;

/// <summary>Portable checkpoint interoperability and publication behavior.</summary>
public sealed class BrowserStorageTests
{
    /// <summary>Creates the save-test catalog.</summary>
    private const string CreateItems = "CREATE TABLE items (id INTEGER)";

    /// <summary>Adds an unsaved item.</summary>
    private const string InsertItem = "INSERT INTO items VALUES (1)";

    /// <summary>Reads persisted items.</summary>
    private const string SelectItems = "SELECT id FROM items";

    /// <summary>Number of overlapping save operations.</summary>
    private const int SaveCount = 2;

    /// <summary>Bound for asynchronous notification.</summary>
    private const int WatchTimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>A backend can return an empty result after the caller cancels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledReadDoesNotCreateEmptyDatabase()
    {
        using var cancellation = new CancellationTokenSource();
        var store = new Store { OnRead = cancellation.Cancel };
        await Assert.That(async () => await BrowserDatabase.OpenAsync(store, "test", new(), cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Persists SQL catalog state and retains reactive observations after reopen.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        var store = new Store();
        using var first = await BrowserDatabase.OpenAsync(store, "test.dbrx", new(), default);
        await first.Database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, value TEXT)", default);
        await first.Database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'browser')", default);
        var version = await first.SaveAsync(default);
        using var reopened = await BrowserDatabase.OpenAsync(store, "test.dbrx", new(), default);
        await Assert.That(reopened.Database.Current.Version).IsEqualTo(version);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in reopened.Database.Current.QuerySql("SELECT value FROM items", default))
        {
            rows.Add(row);
        }

        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["value"]).IsEqualTo("browser");
        using var cancellation = new CancellationTokenSource();
        await using var watch = reopened.Database.WatchAsync(cancellation.Token).GetAsyncEnumerator();
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var pending = watch.MoveNextAsync().AsTask();
        await reopened.Database.ExecuteSqlAsync("INSERT INTO items VALUES (2, 'reactive')", default);
        await Assert.That(await pending.WaitAsync(TimeSpan.FromSeconds(WatchTimeoutSeconds))).IsTrue();
        await Assert.That(watch.Current.Version).IsEqualTo(version + 1);
    }

    /// <summary>Rejects corruption before exposing recovered state.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectCorruptImage()
    {
        using var database = await BrowserDatabase.OpenAsync(new Store(), "test", new(), default);
        var image = await database.ExportAsync(default);
        image[^1] ^= 1;
        await Assert.That(async () => await Database.FromCheckpointAsync(image, new(), default)).Throws<InvalidDataException>();
    }

    /// <summary>Standalone desktop checkpoints preserve SQL state in the browser importer.</summary>
    /// <param name="allocated">Whether to use the allocated page format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ImportPagedDesktopCheckpoint(bool allocated)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "source.dbrx");
        try
        {
            long version;
            await using (var source = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await source.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER PRIMARY KEY)", CancellationToken.None);
                await source.ExecuteSqlAsync("INSERT INTO readings VALUES (1)", CancellationToken.None);
                version = source.Current.Version;
                if (allocated)
                {
                    await source.CheckpointFormat3Async(CancellationToken.None);
                }
                else
                {
                    await source.CheckpointPagedAsync(CancellationToken.None);
                }
            }

            var bytes = await File.ReadAllBytesAsync(path, CancellationToken.None);
            var imported = await Database.FromCheckpointAsync(bytes, new(), CancellationToken.None);
            await Assert.That(imported.Current.Version).IsEqualTo(version);
            var ids = imported.Current.QuerySql("SELECT id FROM readings", CancellationToken.None);
            await Assert.That(await ids.CountAsync(CancellationToken.None)).IsEqualTo(1);
            bytes[^1] ^= 1;
            await Assert.That(async () => await Database.FromCheckpointAsync(bytes, new(), CancellationToken.None)).Throws<InvalidDataException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Failed publication preserves the last stored checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedSavePreservesStoredState()
    {
        var store = new Store();
        using var database = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await database.SaveAsync(default);
        store.Fail = true;
        await database.Database.ExecuteSqlAsync("CREATE TABLE pending (id INTEGER)", default);
        await Assert.That(async () => await database.SaveAsync(default)).Throws<IOException>();
        using var reopened = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await Assert.That(reopened.Database.Current.Version).IsEqualTo(0);
        store.Fail = false;
        var savedVersion = await database.SaveAsync(default);
        using var recovered = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await Assert.That(recovered.Database.Current.Version).IsEqualTo(savedVersion);
        await Assert.That(await recovered.Database.Current.QuerySql("SELECT id FROM pending", default).CountAsync()).IsEqualTo(0);
    }

    /// <summary>Serializes two overlapping saves and captures each snapshot inside the gate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SimultaneousSavesPublishInOrder()
    {
        var store = new BlockingStore();
        using var database = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await database.Database.ExecuteSqlAsync(CreateItems, default);
        var firstVersion = database.Database.Current.Version;
        var first = database.SaveAsync(default).AsTask();
        await store.Started.Task.WaitAsync(TimeSpan.FromSeconds(WatchTimeoutSeconds));
        await database.Database.ExecuteSqlAsync(InsertItem, default);
        var second = database.SaveAsync(default).AsTask();
        await Assert.That(second.IsCompleted).IsFalse();
        store.Release.SetResult();
        await Assert.That(await first).IsEqualTo(firstVersion);
        await Assert.That(await second).IsEqualTo(firstVersion + 1);
        await Assert.That(store.Writes).IsEqualTo(SaveCount);
        using var reopened = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await Assert.That(reopened.Database.Current.Version).IsEqualTo(firstVersion + 1);
        await Assert.That(await reopened.Database.Current.QuerySql(SelectItems, default).CountAsync()).IsEqualTo(1);
    }

    /// <summary>A canceled waiter never publishes and leaves the publication gate usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledSaveDoesNotReplaceOlderCheckpoint()
    {
        var store = new Store();
        using var database = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await database.Database.ExecuteSqlAsync(CreateItems, default);
        var version = await database.SaveAsync(default);
        await database.Database.ExecuteSqlAsync(InsertItem, default);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await database.SaveAsync(cancellation.Token)).Throws<OperationCanceledException>();
        using var older = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await Assert.That(older.Database.Current.Version).IsEqualTo(version);
        await Assert.That(await older.Database.Current.QuerySql(SelectItems, default).CountAsync()).IsEqualTo(0);
        await database.SaveAsync(default);
        using var newer = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await Assert.That(newer.Database.Current.Version).IsEqualTo(version + 1);
        await Assert.That(older.Database.Current.Version).IsEqualTo(version);
    }

    /// <summary>A store without revisions cannot detect older data and keeps the last save.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OlderIndependentHandleCanPublishItsCheckpoint()
    {
        var store = new Store();
        using var first = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await first.Database.ExecuteSqlAsync(CreateItems, default);
        var oldVersion = await first.SaveAsync(default);
        using var older = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await first.Database.ExecuteSqlAsync(InsertItem, default);
        await first.SaveAsync(default);
        await Assert.That(await older.SaveAsync(default)).IsEqualTo(oldVersion);
        using var reopened = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await Assert.That(reopened.Database.Current.Version).IsEqualTo(oldVersion);
        await Assert.That(await reopened.Database.Current.QuerySql(SelectItems, default).CountAsync()).IsEqualTo(0);
        await Assert.That(await first.Database.Current.QuerySql(SelectItems, default).CountAsync()).IsEqualTo(1);
    }

    /// <summary>A handle with older data cannot replace newer data, and continues after a reload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OlderHandleOfVersionedStoreReloads()
    {
        var store = new VersionedStore();
        using var first = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await first.Database.ExecuteSqlAsync(CreateItems, default);
        await first.SaveAsync(default);
        using var older = await first.ReloadAsync(default);
        await first.Database.ExecuteSqlAsync(InsertItem, default);
        var newest = await first.SaveAsync(default);

        // The refused handle keeps its own data, and a second attempt is refused too.
        await older.Database.ExecuteSqlAsync("INSERT INTO items VALUES (2)", default);
        await Assert.That(async () => await older.SaveAsync(default)).Throws<BrowserCheckpointConflictException>();
        await Assert.That(async () => await older.SaveAsync(default)).Throws<BrowserCheckpointConflictException>();
        await Assert.That(await older.Database.Current.QuerySql(SelectItems, default).CountAsync()).IsEqualTo(1);
        using var reloaded = await older.ReloadAsync(default);
        await Assert.That(reloaded.Database.Current.Version).IsEqualTo(newest);
        await reloaded.Database.ExecuteSqlAsync("INSERT INTO items VALUES (2)", default);
        await reloaded.SaveAsync(default);
        using var reopened = await BrowserDatabase.OpenAsync(store, "test", new(), default);
        await Assert.That(await reopened.Database.Current.QuerySql(SelectItems, default).CountAsync()).IsEqualTo(SaveCount);
    }

    /// <summary>The conflict exception has the usual constructors and tells what to do.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConflictExceptionDescribesTheReload()
    {
        const string message = "conflict";
        var cause = new IOException();
        await Assert.That(new BrowserCheckpointConflictException().Message).Contains("Reload the database");
        await Assert.That(new BrowserCheckpointConflictException(message).Message).IsEqualTo(message);
        await Assert.That(new BrowserCheckpointConflictException(message, cause).InnerException).IsSameReferenceAs(cause);
    }

    /// <summary>Validates arguments before consulting the backend.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectInvalidOpenArguments()
    {
        await Assert.That(static async () => await BrowserDatabase.OpenAsync(null!, "test", new(), default)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await BrowserDatabase.OpenAsync(new Store(), "test", null!, default)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await BrowserDatabase.OpenAsync(new Store(), " ", new(), default)).Throws<ArgumentException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await BrowserDatabase.OpenAsync(new Store(), "test", new(), cancellation.Token)).Throws<OperationCanceledException>();
        using var database = await BrowserDatabase.OpenAsync(new Store(), "test", new(), default);
        await Assert.That(async () => await database.ExportAsync(cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>A controlled first publication holds the gate while another save queues.</summary>
    [System.Diagnostics.DebuggerDisplay("Writes = {Writes}")]
    private sealed class BlockingStore : IBrowserCheckpointStore
    {
        /// <summary>Last published image.</summary>
        private byte[]? _image;

        /// <summary>Gets the first-publication signal.</summary>
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the first-publication release.</summary>
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the number of publications.</summary>
        public int Writes { get; private set; }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask<byte[]?> ReadAsync(string name, CancellationToken cancellationToken) => ValueTask.FromResult(_image);

        /// <inheritdoc/>
        public async ValueTask WriteAsync(string name, ReadOnlyMemory<byte> checkpoint, CancellationToken cancellationToken)
        {
            Writes++;
            if (Writes == 1)
            {
                Started.SetResult();
                await Release.Task;
            }

            _image = checkpoint.ToArray();
        }
    }

    /// <summary>In-memory double that compares revisions like the storage module.</summary>
    [System.Diagnostics.DebuggerDisplay("Revision = {_revision}")]
    private sealed class VersionedStore : IVersionedBrowserCheckpointStore
    {
        /// <summary>Last published image.</summary>
        private byte[]? _image;

        /// <summary>Number of publications.</summary>
        private int _revision;

        /// <summary>Gets the revision as text.</summary>
        private string Revision => _image is null ? string.Empty : _revision.ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask<byte[]?> ReadAsync(string name, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask WriteAsync(string name, ReadOnlyMemory<byte> checkpoint, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask<BrowserCheckpoint> ReadVersionedAsync(string name, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new BrowserCheckpoint(_image, Revision));

        /// <inheritdoc/>
        public ValueTask<string> WriteVersionedAsync(string name, ReadOnlyMemory<byte> checkpoint, string expectedRevision, CancellationToken cancellationToken)
        {
            if (expectedRevision != Revision)
            {
                throw new BrowserCheckpointConflictException();
            }

            _image = checkpoint.ToArray();
            _revision++;
            return ValueTask.FromResult(Revision);
        }
    }

    /// <summary>Atomic in-memory checkpoint double.</summary>
    [System.Diagnostics.DebuggerDisplay("Fail = {Fail}")]
    private sealed class Store : IBrowserCheckpointStore
    {
        /// <summary>Last successful publication.</summary>
        private byte[]? _image;

        /// <summary>Gets or sets whether publication fails.</summary>
        public bool Fail { get; set; }

        /// <summary>Gets an optional action to run before returning the stored image.</summary>
        public Action? OnRead { get; init; }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask<byte[]?> ReadAsync(string name, CancellationToken cancellationToken)
        {
            OnRead?.Invoke();
            return ValueTask.FromResult(_image?.ToArray());
        }

        /// <inheritdoc/>
        public ValueTask WriteAsync(string name, ReadOnlyMemory<byte> checkpoint, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Fail)
            {
                throw new IOException("Simulated quota failure.");
            }

            _image = checkpoint.ToArray();
            return ValueTask.CompletedTask;
        }
    }
}
