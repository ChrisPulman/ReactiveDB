// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Provides snapshot-local ordering for text in SQLite index keys.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Initial shared registration set, with ASCII-only name folding.</summary>
    private static readonly ImmutableDictionary<string, Comparison<string>> DefaultCollations =
        ImmutableDictionary.Create<string, Comparison<string>>(SqliteNameComparer.Instance);

    /// <summary>Immutable registrations captured together for the index and its owning table.</summary>
    private ImmutableDictionary<string, Comparison<string>> _collations = DefaultCollations;

    /// <summary>Registers the text order used by the SQLite writer for a named collation.</summary>
    /// <param name="name">SQLite collation name, matched without regard to ASCII letter case.</param>
    /// <param name="comparison">Deterministic, thread-safe comparison returning a negative, zero or positive result.</param>
    /// <exception cref="ArgumentException">The name is blank or already registered.</exception>
    /// <exception cref="ArgumentNullException">The name or comparison is null.</exception>
    /// <exception cref="ObjectDisposedException">The snapshot is closed.</exception>
    /// <remarks>
    /// Register before reading. A registration may override a built-in order. A different order from the
    /// writer can silently miss rows. Active cursors retain their bound order. The comparison receives
    /// decoded non-null text only, without trailing-space or case conversion.
    /// </remarks>
    public void RegisterCollation(string name, Comparison<string> comparison)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(comparison);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (!ImmutableInterlocked.TryAdd(ref _collations, name, comparison))
        {
            throw new ArgumentException("This SQLite collation is already registered.", nameof(name));
        }
    }
}
