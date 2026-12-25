// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Schema features that a source accepts, so that forms offer only what works.</summary>
[Flags]
internal enum DialectFeatures
{
    /// <summary>Only the features common to every source.</summary>
    None = 0,

    /// <summary>Tables can be created and changed.</summary>
    Design = 1 << 0,

    /// <summary>Tables live in named schemas that can be created and removed.</summary>
    Schemas = 1 << 1,

    /// <summary>Foreign keys accept delete and update actions.</summary>
    ReferenceActions = 1 << 2,

    /// <summary>Columns can receive identity values.</summary>
    Identity = 1 << 3,

    /// <summary>Columns can be computed from other columns.</summary>
    ComputedColumns = 1 << 4,

    /// <summary>Checks and foreign keys can be named.</summary>
    NamedChecks = 1 << 5,

    /// <summary>Indexes accept a condition.</summary>
    PartialIndexes = 1 << 6,

    /// <summary>Schema changes roll back when a later step fails.</summary>
    TransactionalDesign = 1 << 7,

    /// <summary>Names can contain spaces and other characters.</summary>
    QuotedNames = 1 << 8,

    /// <summary>Sequences can be created.</summary>
    Sequences = 1 << 9,

    /// <summary>Reusable SQL functions can be created without a programming language.</summary>
    Macros = 1 << 10,

    /// <summary>Columns can be reordered.</summary>
    ColumnOrder = 1 << 11,

    /// <summary>Indexes accept expressions and not only columns.</summary>
    ExpressionIndexes = 1 << 12,

    /// <summary>Statements can run when rows change.</summary>
    Triggers = 1 << 13,

    /// <summary>Functions and procedures can be created with their CREATE statement.</summary>
    Routines = 1 << 14,

    /// <summary>Tables and columns can have a description.</summary>
    Comments = 1 << 15,

    /// <summary>A stored column can start and stop to number its rows.</summary>
    IdentityChanges = 1 << 16,

    /// <summary>A computed column has a type of its own, which does not follow from its formula.</summary>
    ComputedTypes = 1 << 17,
}
