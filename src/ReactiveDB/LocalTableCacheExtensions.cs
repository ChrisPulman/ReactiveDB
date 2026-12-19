// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Opts typed database reads into a private bounded cache.</summary>
public static class LocalTableCacheExtensions
{
    /// <summary>Default retained table versions.</summary>
    private const int DefaultSnapshotCapacity = 2;

    /// <summary>Default retained row references.</summary>
    private const int DefaultRowCapacity = 65_536;

    /// <summary>Local cache factory members.</summary>
    /// <param name="database">Source catalog.</param>
    extension(Database database)
    {
        /// <summary>Creates a private cache with default bounds.</summary>
        /// <typeparam name="TKey">Primary key type.</typeparam>
        /// <typeparam name="TRow">Immutable row type.</typeparam>
        /// <param name="definition">Typed table identifier.</param>
        /// <returns>A reusable cache.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public LocalTableCache<TKey, TRow> WithLocalCache<TKey, TRow>(TableDefinition<TKey, TRow> definition)
            where TKey : notnull => database.WithLocalCache(definition, DefaultSnapshotCapacity, DefaultRowCapacity);

        /// <summary>Creates a private cache with a custom row bound.</summary>
        /// <typeparam name="TKey">Primary key type.</typeparam>
        /// <typeparam name="TRow">Immutable row type.</typeparam>
        /// <param name="definition">Typed table identifier.</param>
        /// <param name="maxRows">Maximum retained row references.</param>
        /// <returns>A reusable cache.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public LocalTableCache<TKey, TRow> WithLocalCache<TKey, TRow>(TableDefinition<TKey, TRow> definition, int maxRows)
            where TKey : notnull => database.WithLocalCache(definition, DefaultSnapshotCapacity, maxRows);

        /// <summary>Creates a private cache with custom version and row bounds.</summary>
        /// <typeparam name="TKey">Primary key type.</typeparam>
        /// <typeparam name="TRow">Immutable row type.</typeparam>
        /// <param name="definition">Typed table identifier.</param>
        /// <param name="maxSnapshots">Maximum retained immutable table indexes.</param>
        /// <param name="maxRows">Maximum retained row references.</param>
        /// <returns>A reusable cache.</returns>
        public LocalTableCache<TKey, TRow> WithLocalCache<TKey, TRow>(TableDefinition<TKey, TRow> definition, int maxSnapshots, int maxRows)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(database);
            return new(() => database.Current, definition, maxSnapshots, maxRows);
        }
    }

    /// <summary>File-backed table cache factory members.</summary>
    /// <param name="database">Open file catalog.</param>
    extension(DatabaseFile database)
    {
        /// <summary>Creates a private cache with default bounds.</summary>
        /// <typeparam name="TKey">Primary key type.</typeparam>
        /// <typeparam name="TRow">Immutable row type.</typeparam>
        /// <param name="definition">Typed table identifier.</param>
        /// <returns>A reusable cache.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public LocalTableCache<TKey, TRow> WithLocalCache<TKey, TRow>(TableDefinition<TKey, TRow> definition)
            where TKey : notnull => database.WithLocalCache(definition, DefaultSnapshotCapacity, DefaultRowCapacity);

        /// <summary>Creates a private cache with a custom row bound.</summary>
        /// <typeparam name="TKey">Primary key type.</typeparam>
        /// <typeparam name="TRow">Immutable row type.</typeparam>
        /// <param name="definition">Typed table identifier.</param>
        /// <param name="maxRows">Maximum retained row references.</param>
        /// <returns>A reusable cache.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public LocalTableCache<TKey, TRow> WithLocalCache<TKey, TRow>(TableDefinition<TKey, TRow> definition, int maxRows)
            where TKey : notnull => database.WithLocalCache(definition, DefaultSnapshotCapacity, maxRows);

        /// <summary>Creates a private cache with custom version and row bounds.</summary>
        /// <typeparam name="TKey">Primary key type.</typeparam>
        /// <typeparam name="TRow">Immutable row type.</typeparam>
        /// <param name="definition">Typed table identifier.</param>
        /// <param name="maxSnapshots">Maximum retained immutable table indexes.</param>
        /// <param name="maxRows">Maximum retained row references.</param>
        /// <returns>A reusable cache.</returns>
        public LocalTableCache<TKey, TRow> WithLocalCache<TKey, TRow>(TableDefinition<TKey, TRow> definition, int maxSnapshots, int maxRows)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(database);
            return new(() => database.Current, definition, maxSnapshots, maxRows);
        }
    }

    /// <summary>Local cache factory members.</summary>
    /// <param name="snapshot">Source catalog.</param>
    extension(DatabaseSnapshot snapshot)
    {
        /// <summary>Creates a private cache with default bounds.</summary>
        /// <typeparam name="TKey">Primary key type.</typeparam>
        /// <typeparam name="TRow">Immutable row type.</typeparam>
        /// <param name="definition">Typed table identifier.</param>
        /// <returns>A reusable cache.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public LocalTableCache<TKey, TRow> WithLocalCache<TKey, TRow>(TableDefinition<TKey, TRow> definition)
            where TKey : notnull => snapshot.WithLocalCache(definition, DefaultSnapshotCapacity, DefaultRowCapacity);

        /// <summary>Creates a private cache with a custom row bound.</summary>
        /// <typeparam name="TKey">Primary key type.</typeparam>
        /// <typeparam name="TRow">Immutable row type.</typeparam>
        /// <param name="definition">Typed table identifier.</param>
        /// <param name="maxRows">Maximum retained row references.</param>
        /// <returns>A reusable cache.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public LocalTableCache<TKey, TRow> WithLocalCache<TKey, TRow>(TableDefinition<TKey, TRow> definition, int maxRows)
            where TKey : notnull => snapshot.WithLocalCache(definition, DefaultSnapshotCapacity, maxRows);

        /// <summary>Creates a private cache with custom version and row bounds.</summary>
        /// <typeparam name="TKey">Primary key type.</typeparam>
        /// <typeparam name="TRow">Immutable row type.</typeparam>
        /// <param name="definition">Typed table identifier.</param>
        /// <param name="maxSnapshots">Maximum retained immutable table indexes.</param>
        /// <param name="maxRows">Maximum retained row references.</param>
        /// <returns>A reusable cache.</returns>
        public LocalTableCache<TKey, TRow> WithLocalCache<TKey, TRow>(TableDefinition<TKey, TRow> definition, int maxSnapshots, int maxRows)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(snapshot);
            return new(() => snapshot, definition, maxSnapshots, maxRows);
        }
    }
}
