// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Two versions of a table in the spelling of both engines. Parts mean the same when they are the same in one of them.</summary>
/// <param name="Source">Table of the source.</param>
/// <param name="Stored">Stored table.</param>
/// <param name="Spelled">Stored table as the requested one would be written.</param>
/// <param name="SourceSpelled">Table of the source as its own engine writes it.</param>
/// <param name="StoredBack">Stored table as the engine of the source would write it.</param>
internal sealed record TableForms(TableModel Source, TableModel Stored, TableModel Spelled, TableModel SourceSpelled, TableModel StoredBack)
{
    /// <summary>Creates the forms of two tables.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="source">Rules of the source.</param>
    /// <param name="stored">Stored table.</param>
    /// <param name="target">Rules of the target.</param>
    /// <returns>The forms.</returns>
    internal static TableForms Create(TableModel table, ISqlDialect source, TableModel stored, ISqlDialect target) => source == target
        ? new(table, stored, stored, table, stored)
        : new(table, stored, Convert(stored, target, target), Convert(table, source, source), Convert(stored, target, source));

    /// <summary>Writes a table for another engine.</summary>
    /// <param name="table">Table.</param>
    /// <param name="from">Rules of its engine.</param>
    /// <param name="to">Rules of the other engine.</param>
    /// <returns>The table.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableModel Convert(TableModel table, ISqlDialect from, ISqlDialect to) => new ModelTranslator(from, to, [table], false).Convert(table);
}
