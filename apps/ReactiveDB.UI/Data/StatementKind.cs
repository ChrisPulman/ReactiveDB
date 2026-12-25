// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>How a statement must be submitted to a database.</summary>
internal enum StatementKind
{
    /// <summary>A command reporting an affected row count.</summary>
    Command = 0,

    /// <summary>A read returning rows.</summary>
    Query = 1,

    /// <summary>A write that also returns rows.</summary>
    Returning = 2,

    /// <summary>An explicit transaction frame.</summary>
    Transaction = 3,
}
