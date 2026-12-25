// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>One file of an export.</summary>
/// <param name="Path">Destination path.</param>
/// <param name="Tables">Prepares the rows of each table in the file.</param>
internal sealed record ExportFile(string Path, IReadOnlyList<Func<CancellationToken, Task<TransferRows>>> Tables);
