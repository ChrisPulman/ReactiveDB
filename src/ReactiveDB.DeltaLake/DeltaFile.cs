// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>One live data file.</summary>
/// <param name="path">Escaped path in the log.</param>
/// <param name="partitions">Raw partition values.</param>
/// <param name="deletions">Optional deletion vector.</param>
[DebuggerDisplay("{Path}")]
internal sealed class DeltaFile(string path, Dictionary<string, object?>? partitions, DeltaDeletionVector? deletions)
{
    /// <summary>Gets the escaped path in the log.</summary>
    internal string Path { get; } = path;

    /// <summary>Gets the optional deletion vector.</summary>
    internal DeltaDeletionVector? Deletions { get; } = deletions;

    /// <summary>Gets the partition values, which are raw until the snapshot is complete.</summary>
    internal Dictionary<string, object?>? Partitions { get; private set; } = partitions;

    /// <summary>Replaces the raw partition values with typed values.</summary>
    /// <param name="values">Typed values by logical name.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Bind(Dictionary<string, object?>? values) => Partitions = values;

    /// <summary>Compares files by path and deletion vector, as the log does.</summary>
    internal sealed class IdentityComparer : IEqualityComparer<DeltaFile>
    {
        /// <summary>Shared comparer.</summary>
        internal static readonly IdentityComparer Instance = new();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool Equals(DeltaFile? x, DeltaFile? y) => (x!.Path, x.Deletions?.Identity).Equals((y!.Path, y.Deletions?.Identity));

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public int GetHashCode(DeltaFile obj) => obj.Path.GetHashCode(StringComparison.Ordinal);
    }
}
