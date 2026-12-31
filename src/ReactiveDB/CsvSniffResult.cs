// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A discovered CSV dialect, ordered SQL schema and reproducible reader call.</summary>
/// <param name="Delimiter">Selected field separator.</param>
/// <param name="Quote">Selected quotation character.</param>
/// <param name="Escape">Selected escape character.</param>
/// <param name="Header">Whether the first retained record contains column names.</param>
/// <param name="Columns">Ordered names and SQL declarations. Empty input has an empty schema unless explicitly declared.</param>
/// <param name="ReaderInvocation">A read_csv call with the selected dialect and schema fixed explicitly.</param>
[System.Diagnostics.DebuggerDisplay("{ReaderInvocation,nq}")]
public sealed record CsvSniffResult(char Delimiter, char Quote, char Escape, bool Header, IReadOnlyDictionary<string, string> Columns, string ReaderInvocation);
