// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>What an exported folder cannot hold.</summary>
/// <param name="Macros">Names of the macros, which are never exported.</param>
/// <param name="NotCsv">Columns that CSV files cannot store, with their types.</param>
/// <param name="NotParquet">Columns that Parquet files cannot store, with their types.</param>
/// <param name="Reserved">Tables with a name that Windows keeps for devices, such as aux. Windows cannot create the files of these tables.</param>
internal sealed record FolderLimits(IReadOnlyList<string> Macros, IReadOnlyList<string> NotCsv, IReadOnlyList<string> NotParquet, IReadOnlyList<string> Reserved);
