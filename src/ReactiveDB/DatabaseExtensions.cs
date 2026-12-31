// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Shares a database's extension lifetime across its immutable table versions.</summary>
internal sealed class DatabaseExtensions
{
    /// <summary>File paths of file-backed databases, kept outside each instance so in-memory databases pay nothing.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DatabaseExtensions, string> StoragePaths = [];

    /// <summary>Serializes replacement of the statement capture cache.</summary>
    private readonly Lock _captureLock = new();

    /// <summary>Bindings that apply before any activation, or null.</summary>
    private readonly SqlStatementBindings? _baseline;

    /// <summary>Last observed immutable lifecycle state.</summary>
    private object? _state;

    /// <summary>Statement inputs associated with the last observed state.</summary>
    private ExtensionStatementCapture? _capture;

    /// <summary>Initializes a new instance of the <see cref="DatabaseExtensions"/> class.</summary>
    /// <param name="dispatcher">Database-owned static command dispatcher.</param>
    /// <param name="baseline">Bindings that apply before any activation.</param>
    internal DatabaseExtensions(StaticExtensionCommandDispatcher<object, SqlStatementBindings> dispatcher, SqlStatementBindings? baseline = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        Dispatcher = dispatcher;
        _baseline = baseline;
    }

    /// <summary>Gets the database file path, or null for an in-memory database.</summary>
    internal string? Storage => StoragePaths.TryGetValue(this, out var path) ? path : null;

    /// <summary>Gets the database-owned activation dispatcher.</summary>
    internal StaticExtensionCommandDispatcher<object, SqlStatementBindings> Dispatcher { get; }

    /// <summary>Records the file path of a file-backed database.</summary>
    /// <param name="path">Database file path.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Store(string path) => StoragePaths.AddOrUpdate(this, path);

    /// <summary>Captures services published when a statement starts binding.</summary>
    /// <returns>Immutable spatial service, or null before activation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlStatementBindings? Capture() => Dispatcher.Loaded.GetValueOrDefault("spatial");

    /// <summary>Captures one atomic activation boundary for all statement inputs.</summary>
    /// <returns>Immutable services and deferred metadata.</returns>
    internal ExtensionStatementCapture CaptureStatement()
    {
        var state = Dispatcher.CaptureStatement();
        lock (_captureLock)
        {
            if (!ReferenceEquals(state, _state))
            {
                _capture = new(SqlStatementBindings.Combine(_baseline is null ? state.Loaded.Values : [_baseline, .. state.Loaded.Values]), () => Dispatcher.CaptureCatalog(state));
                _state = state;
            }

            return _capture!;
        }
    }
}
