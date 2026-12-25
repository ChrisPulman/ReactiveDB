// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Features.Design;

/// <summary>What the dialog for the word search of a table needs to know.</summary>
/// <param name="Table">Definition of the table.</param>
/// <param name="Exists">Whether the table has the index.</param>
/// <param name="WordTables">Tables that can supply ignored words.</param>
internal sealed record FullTextState(TableModel Table, bool Exists, IReadOnlyList<string> WordTables);
