// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Supplies one consistent set of bindings while expanding nested views.</summary>
/// <param name="Resolve">Reads a table or view in the captured catalog.</param>
/// <param name="Depth">Enclosing view count.</param>
/// <param name="Started">Transaction start when available.</param>
/// <param name="Random">Connection random owner.</param>
/// <param name="Bindings">Captured extension services.</param>
internal readonly record struct SqlCatalog(
    Func<string, ISqlSource> Resolve,
    int Depth,
    SqlTransactionContext? Started = default,
    SqlConnectionRandom? Random = null,
    SqlStatementBindings? Bindings = null);
