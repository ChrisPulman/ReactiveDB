// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Maintains full-text declarations and immutable snapshot caches.</summary>
internal sealed partial class SqlTable
{
    /// <summary>Gets the immutable index for this row snapshot.</summary>
    internal FullTextExpressionIndex? FullTextIndex { get; private set; }

    /// <summary>Gets the durable full-text declaration for this table version.</summary>
    internal SqlFtsDefinition? FullText { get; private set; }

    /// <summary>Validates and replaces the full-text declaration atomically.</summary>
    /// <param name="definition">Replacement declaration, or null to remove it.</param>
    /// <param name="token">Index build cancellation.</param>
    internal void SetFullText(SqlFtsDefinition? definition, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var index = definition?.Build(this, token);
        FullText = definition;
        FullTextIndex = index;
        IndexesChanged = true;
    }
}
