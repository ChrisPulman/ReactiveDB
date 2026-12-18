// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Immutable physical leaf identity and encoded level bounds.</summary>
/// <param name="Ordinal">Zero-based physical column ordinal.</param>
/// <param name="SchemaIndex">Zero-based preorder index including the root.</param>
/// <param name="TopLevelFieldIndex">Zero-based immediate root child ordinal.</param>
/// <param name="Path">Exact path components excluding the root.</param>
/// <param name="MaxDefinitionLevel">Number of optional or repeated nodes in the path.</param>
/// <param name="MaxRepetitionLevel">Number of repeated nodes in the path.</param>
/// <param name="RepeatedAncestorDefinitionLevels">Definition thresholds in root-to-leaf order, including a repeated leaf itself.</param>
[System.Diagnostics.DebuggerDisplay("Ordinal = {Ordinal}; D = {MaxDefinitionLevel}; R = {MaxRepetitionLevel}")]
internal sealed record ParquetNestedLeaf(
    int Ordinal,
    int SchemaIndex,
    int TopLevelFieldIndex,
    IReadOnlyList<string> Path,
    int MaxDefinitionLevel,
    int MaxRepetitionLevel,
    IReadOnlyList<int> RepeatedAncestorDefinitionLevels);
