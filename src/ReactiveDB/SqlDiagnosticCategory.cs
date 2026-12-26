// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stage or condition responsible for a SQL failure.</summary>
public enum SqlDiagnosticCategory
{
    /// <summary>Invalid source token.</summary>
    Lexical = 0,

    /// <summary>Invalid statement structure.</summary>
    Syntax = 1,

    /// <summary>Unresolved or ambiguous reference.</summary>
    Binding = 2,

    /// <summary>Catalog lookup failure.</summary>
    Catalog = 3,

    /// <summary>Value outside the destination domain.</summary>
    Conversion = 4,

    /// <summary>Integrity constraint violation.</summary>
    Constraint = 5,

    /// <summary>Statement budget exhausted.</summary>
    ResourceLimit = 6,

    /// <summary>Operation cancelled.</summary>
    Cancellation = 7,

    /// <summary>Other evaluation failure.</summary>
    Execution = 8,
}
