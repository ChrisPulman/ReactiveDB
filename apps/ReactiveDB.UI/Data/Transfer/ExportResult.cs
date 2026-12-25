// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>What an export wrote.</summary>
/// <param name="Files">Paths of the files.</param>
/// <param name="Rows">Number of rows.</param>
/// <param name="Bytes">Size of all files.</param>
/// <param name="Notes">Remarks for the user.</param>
internal sealed record ExportResult(IReadOnlyList<string> Files, long Rows, long Bytes, IReadOnlyList<string> Notes);
