// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using ReactiveDB.UI.Platform;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Stored;

/// <summary>A list that is kept in its own file. Files are read and written in the background.</summary>
/// <typeparam name="T">Type of the entries.</typeparam>
internal sealed class StoredList<T> : IAsyncDisposable
    where T : class
{
    /// <summary>File, or null to keep the entries in memory.</summary>
    private readonly ProfileFile<IReadOnlyList<T>>? _file;

    /// <summary>Protects the order of the changes.</summary>
    private readonly Lock _gate = new();

    /// <summary>Reading of the file or latest change. Changes never overlap.</summary>
    private Task _work;

    /// <summary>Whether the owner ended.</summary>
    private bool _isDisposed;

    /// <summary>Initializes a new instance of the <see cref="StoredList{T}"/> class.</summary>
    /// <param name="path">File, or null to keep the entries in memory.</param>
    /// <param name="type">Describes the entries.</param>
    internal StoredList(string? path, JsonTypeInfo<List<T>> type)
    {
        _file = path is null
            ? null
            : new(path, json => JsonSerializer.Deserialize(json, type)?.FindAll(static item => item is not null), items => JsonSerializer.SerializeToUtf8Bytes([.. items], type));
        _work = _file is { } file ? Task.Run(() => Load(file)) : Task.CompletedTask;
    }

    /// <summary>Gets the entries.</summary>
    internal IReadOnlyList<T> Items { get; private set; } = [];

    /// <summary>Gets a signal raised after a change, on any thread.</summary>
    internal Signal<StoredList<T>> Changed { get; } = new();

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _work.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _isDisposed = true;
        Changed.Dispose();
    }

    /// <summary>Changes the entries and stores them. Entries that another window stored in the meantime are kept.</summary>
    /// <param name="change">Creates the new entries.</param>
    /// <returns>Completion of the change and its writing.</returns>
    internal async Task UpdateAsync(Func<IReadOnlyList<T>, IReadOnlyList<T>> change)
    {
        Task work;
        lock (_gate)
        {
            work = ChangeAsync(_work, change);
            _work = work;
        }

        await work.ConfigureAwait(false);
    }

    /// <summary>Waits until the file is read and pending changes are written.</summary>
    /// <returns>Completion of the work.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task FlushAsync() => _work;

    /// <summary>Applies a change after the previous one.</summary>
    /// <param name="previous">Earlier work. Its caller hears about its failure.</param>
    /// <param name="change">Creates the new entries.</param>
    /// <returns>Completion of the change.</returns>
    private async Task ChangeAsync(Task previous, Func<IReadOnlyList<T>, IReadOnlyList<T>> change)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (_file is { } file)
        {
            await Task.Run(() => StoreAsync(file, change)).ConfigureAwait(false);
        }
        else
        {
            Items = change(Items);
        }

        Publish();
    }

    /// <summary>Tells the interface that the entries changed.</summary>
    private void Publish()
    {
        if (!_isDisposed)
        {
            Changed.OnNext(this);
        }
    }

    /// <summary>Reads the file.</summary>
    /// <param name="file">File.</param>
    private void Load(ProfileFile<IReadOnlyList<T>> file)
    {
        if (file.TryRead(out var items) && items is not null)
        {
            Items = items;
        }

        Publish();
    }

    /// <summary>Changes the newest entries and replaces the file.</summary>
    /// <param name="file">File.</param>
    /// <param name="change">Creates the new entries.</param>
    /// <returns>Completion of the write.</returns>
    private async Task StoreAsync(ProfileFile<IReadOnlyList<T>> file, Func<IReadOnlyList<T>, IReadOnlyList<T>> change)
    {
        var items = change(Items);
        try
        {
            Items = await file.ChangeAsync(change, items).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The entries still apply to this run when the profile is read only.
            Items = items;
            System.Diagnostics.Trace.TraceWarning($"A list was not saved: {error.Message}");
        }
    }
}
