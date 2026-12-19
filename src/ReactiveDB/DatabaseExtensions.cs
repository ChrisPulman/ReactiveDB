// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Shares a database's extension lifetime across its immutable table versions.</summary>
internal sealed class DatabaseExtensions
{
    /// <summary>Serializes replacement of the statement capture cache.</summary>
    private readonly Lock _captureLock = new();

    /// <summary>Last observed immutable lifecycle state.</summary>
    private object? _state;

    /// <summary>Statement inputs associated with the last observed state.</summary>
    private ExtensionStatementCapture? _capture;

    /// <summary>Initializes a new instance of the <see cref="DatabaseExtensions"/> class.</summary>
    /// <param name="dispatcher">Database-owned static command dispatcher.</param>
    internal DatabaseExtensions(StaticExtensionCommandDispatcher<object, SqlStatementBindings> dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        Dispatcher = dispatcher;
    }

    /// <summary>Gets or sets the database file path, or null for an in-memory database.</summary>
    internal string? Storage { get; set; }

    /// <summary>Gets the database-owned activation dispatcher.</summary>
    internal StaticExtensionCommandDispatcher<object, SqlStatementBindings> Dispatcher { get; }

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
                _capture = new(state.Loaded.GetValueOrDefault("spatial"), () => Dispatcher.CaptureCatalog(state));
                _state = state;
            }

            return _capture!;
        }
    }
}
