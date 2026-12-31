// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Immutable metadata without factories, configuration or exception messages.</summary>
/// <param name="ExtensionName">Stable extension identity.</param>
/// <param name="ExtensionVersion">Original semantic version text.</param>
/// <param name="Bundled">Whether the descriptor is bundled.</param>
/// <param name="Installed">Captured installation state.</param>
/// <param name="Loaded">Captured activation state.</param>
/// <param name="Dependencies">Required identities.</param>
/// <param name="Capabilities">Declared capabilities.</param>
/// <param name="MinimumEngineVersion">Inclusive contract minimum.</param>
/// <param name="MaximumEngineVersion">Inclusive contract maximum.</param>
/// <param name="FailureCode">Sanitized failure outcome.</param>
internal sealed record ExtensionCatalogRow(
    string ExtensionName,
    string ExtensionVersion,
    bool Bundled,
    bool Installed,
    bool Loaded,
    ImmutableArray<string> Dependencies,
    ImmutableArray<string> Capabilities,
    string MinimumEngineVersion,
    string MaximumEngineVersion,
    ExtensionCatalogFailure FailureCode)
{
    /// <summary>Gets a value indicating whether the extension provides an experimental feature.</summary>
    internal bool Experimental { get; init; }

    /// <summary>Gets the newest object version that the extension reads, or zero.</summary>
    internal int StorageVersion { get; init; }
}
