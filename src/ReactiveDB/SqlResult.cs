// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Bound output schema and lazy execution stream, including for empty results.</summary>
/// <param name="Names">Column names in projection order.</param>
/// <param name="Rows">Result stream.</param>
/// <param name="Origin">Direct SQL table and its projection for schema-preserving copies.</param>
internal readonly record struct SqlResult(string[] Names, IAsyncEnumerable<Row> Rows, SqlOrigin? Origin = null);
