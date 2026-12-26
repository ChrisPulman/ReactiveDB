// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Classifies a token by its effect on the end of a select-list expression.</summary>
internal enum SqlSelectWord
{
    /// <summary>Start of a statement.</summary>
    Start = 0,

    /// <summary>Identifier without a reserved meaning.</summary>
    Name = 1,

    /// <summary>String or named parameter.</summary>
    Value = 2,

    /// <summary>Numeric literal or positional parameter.</summary>
    Number = 3,

    /// <summary>Opening delimiter.</summary>
    Open = 4,

    /// <summary>Closing delimiter.</summary>
    Close = 5,

    /// <summary>Item separator.</summary>
    Comma = 6,

    /// <summary>Qualification dot.</summary>
    Dot = 7,

    /// <summary>Operator that needs a following operand.</summary>
    Symbol = 8,

    /// <summary>Projection keyword.</summary>
    Select = 9,

    /// <summary>Label keyword.</summary>
    As = 10,

    /// <summary>Source clause.</summary>
    From = 11,

    /// <summary>Clause that ends a select list.</summary>
    Clause = 12,

    /// <summary>Duplicate elimination or conflict clause.</summary>
    On = 13,

    /// <summary>Grouping clause or the second word of WITHIN GROUP.</summary>
    Group = 14,

    /// <summary>Set operator.</summary>
    Set = 15,

    /// <summary>Projection of changed rows.</summary>
    Returning = 16,

    /// <summary>Logical negation.</summary>
    Not = 17,

    /// <summary>Null, truth or distinctness test.</summary>
    Is = 18,

    /// <summary>Predicate that can follow NOT.</summary>
    Compare = 19,

    /// <summary>First word of SIMILAR TO.</summary>
    Similar = 20,

    /// <summary>Second word of SIMILAR TO.</summary>
    To = 21,

    /// <summary>Infix or postfix keyword that needs an operand.</summary>
    Infix = 22,

    /// <summary>First word of AT TIME ZONE.</summary>
    At = 23,

    /// <summary>First word of a WITH TIME ZONE type.</summary>
    With = 24,

    /// <summary>Second word of a time zone phrase.</summary>
    Time = 25,

    /// <summary>Last word of a time zone phrase.</summary>
    Zone = 26,

    /// <summary>AT TIME prefix.</summary>
    AtTime = 27,

    /// <summary>WITH TIME prefix.</summary>
    WithTime = 28,

    /// <summary>First word of WITHIN GROUP.</summary>
    Within = 29,

    /// <summary>Duplicate elimination.</summary>
    Distinct = 30,

    /// <summary>IS DISTINCT prefix that needs FROM.</summary>
    DistinctFrom = 31,

    /// <summary>Quantifier or duplicate retention.</summary>
    All = 32,

    /// <summary>Conditional expression.</summary>
    Case = 33,

    /// <summary>Branch of a conditional expression.</summary>
    Branch = 34,

    /// <summary>End of a conditional expression.</summary>
    CaseEnd = 35,

    /// <summary>Interval type or literal prefix.</summary>
    Interval = 36,

    /// <summary>Interval literal text with an optional unit.</summary>
    IntervalText = 37,

    /// <summary>Reserved word that completes an operand or clause.</summary>
    Reserved = 38,

    /// <summary>Reserved word that introduces an operand or relation.</summary>
    Lead = 39,

    /// <summary>Row mutation.</summary>
    Mutation = 40,

    /// <summary>Schema definition.</summary>
    Definition = 41,
}
