// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;

namespace ReactiveDB;

/// <summary>Provides snapshot-local deterministic functions for SQLite schema expressions.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Registered implementations keyed by ASCII-folded name and argument count.</summary>
    private ImmutableDictionary<(string Name, int Count), ApplicationScalarCallback> _functions =
        ImmutableDictionary<(string Name, int Count), ApplicationScalarCallback>.Empty;

    /// <summary>Registers a trusted deterministic function for generated columns and index expressions.</summary>
    /// <param name="name">SQLite function name, at most 255 UTF-8 bytes.</param>
    /// <param name="argumentCount">Fixed argument count or minus one for a variable argument count.</param>
    /// <param name="implementation">Thread-safe synchronous callback accepting SQLite storage values.</param>
    /// <exception cref="ArgumentException">The name or signature is invalid or duplicated.</exception>
    /// <exception cref="ArgumentNullException">The name or implementation is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The argument count exceeds the expression budget.</exception>
    /// <exception cref="ObjectDisposedException">The snapshot is closed.</exception>
    /// <remarks>
    /// A snapshot schema can cause these callbacks to run. Register only side-effect-free implementations
    /// matching the writer, before reading or migrating. Exact signatures precede variable signatures,
    /// followed by built-ins. Supported results are null, long, double, string and byte arrays.
    /// </remarks>
    public void RegisterFunction(string name, int argumentCount, ApplicationScalarCallback implementation)
    {
        const int nameLimit = 255;
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(implementation);
        ArgumentOutOfRangeException.ThrowIfLessThan(argumentCount, -1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(argumentCount, SqliteFunctionScope.MaximumNodes);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (name.Contains('\0') || Encoding.UTF8.GetByteCount(name) > nameLimit)
        {
            throw new ArgumentException("Invalid SQLite function name.", nameof(name));
        }

        var key = (SqliteGeneratedFunctions.AsciiCase(name, true), argumentCount);
        if (!ImmutableInterlocked.TryAdd(ref _functions, key, implementation))
        {
            throw new ArgumentException("This SQLite function signature is already registered.", nameof(name));
        }
    }

    /// <summary>Captures registrations and cancellation for one reader.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Stable function bindings.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqliteFunctionScope CaptureFunctions(CancellationToken token) => new(Volatile.Read(ref _functions), token);
}
