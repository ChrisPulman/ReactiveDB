// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>A table in a script.</summary>
/// <param name="Stored">Definition in the source.</param>
/// <param name="Written">Definition in the dialect of the script, without references that must wait.</param>
/// <param name="Late">References to tables that do not exist yet when this one is created.</param>
/// <param name="Statements">Statements that create the table, empty when it cannot be written.</param>
internal sealed record ScriptTable(TableModel Stored, TableModel Written, IReadOnlyList<ForeignKeyModel> Late, IReadOnlyList<DesignStep> Statements);
