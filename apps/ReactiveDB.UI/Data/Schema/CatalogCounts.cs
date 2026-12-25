// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The entries of a schema that the explorer keeps in folders.</summary>
/// <param name="Sequences">Number of sequences.</param>
/// <param name="Routines">Number of functions and procedures.</param>
internal readonly record struct CatalogCounts(long Sequences, long Routines);
