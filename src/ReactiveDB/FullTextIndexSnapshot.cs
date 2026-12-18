// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains the source snapshot, analyzer identity and immutable search payload.</summary>
/// <typeparam name="TPayload">Immutable payload type.</typeparam>
[System.Diagnostics.DebuggerDisplay("Analyzer = {AnalyzerIdentity}")]
internal sealed class FullTextIndexSnapshot<TPayload>
    where TPayload : class
{
    /// <summary>Initializes a new instance of the <see cref="FullTextIndexSnapshot{TPayload}"/> class.</summary>
    /// <param name="source">Retained source.</param>
    /// <param name="analyzerIdentity">Analyzer identity.</param>
    /// <param name="payload">Immutable payload.</param>
    internal FullTextIndexSnapshot(DatabaseSnapshot source, string analyzerIdentity, TPayload payload)
    {
        Source = source;
        AnalyzerIdentity = analyzerIdentity;
        Payload = payload;
    }

    /// <summary>Gets the retained source snapshot.</summary>
    internal DatabaseSnapshot Source { get; }

    /// <summary>Gets the versioned analyzer configuration identity.</summary>
    internal string AnalyzerIdentity { get; }

    /// <summary>Gets the immutable payload.</summary>
    internal TPayload Payload { get; }

    /// <summary>Checks source identity and analyzer configuration without mutating the index.</summary>
    /// <param name="source">Current source snapshot.</param>
    /// <param name="analyzerIdentity">Current analyzer identity.</param>
    /// <returns>Whether explicit rebuild is needed.</returns>
    internal bool IsStale(DatabaseSnapshot source, string analyzerIdentity)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(analyzerIdentity);
        return !ReferenceEquals(Source, source) || !StringComparer.Ordinal.Equals(AnalyzerIdentity, analyzerIdentity);
    }
}
