// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Shares a database's extension lifetime across its immutable table versions.</summary>
internal sealed class DatabaseExtensions
{
    /// <summary>Initializes a new instance of the <see cref="DatabaseExtensions"/> class.</summary>
    /// <param name="dispatcher">Database-owned static command dispatcher.</param>
    internal DatabaseExtensions(StaticExtensionCommandDispatcher<object, SqlStatementBindings> dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        Dispatcher = dispatcher;
    }

    /// <summary>Gets the database-owned activation dispatcher.</summary>
    internal StaticExtensionCommandDispatcher<object, SqlStatementBindings> Dispatcher { get; }

    /// <summary>Captures services published when a statement starts binding.</summary>
    /// <returns>Immutable spatial service, or null before activation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlStatementBindings? Capture() => Dispatcher.Loaded.GetValueOrDefault("spatial");
}
