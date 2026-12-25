// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>What a folder with an exported database holds.</summary>
/// <param name="Format">Format of the rows.</param>
/// <param name="Tables">Table names with their schemas.</param>
/// <param name="Schemas">Schemas besides the main one.</param>
/// <param name="Bytes">Size of the files.</param>
internal sealed record FolderContents(string Format, IReadOnlyList<string> Tables, IReadOnlyList<string> Schemas, long Bytes);
