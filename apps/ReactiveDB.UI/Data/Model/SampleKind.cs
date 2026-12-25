// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Model;

/// <summary>How the values of a column are made.</summary>
internal enum SampleKind
{
    /// <summary>The source fills the column.</summary>
    Default = 0,

    /// <summary>Following numbers.</summary>
    Sequence = 1,

    /// <summary>First names.</summary>
    FirstName = 2,

    /// <summary>Family names.</summary>
    LastName = 3,

    /// <summary>First and family names.</summary>
    FullName = 4,

    /// <summary>Email addresses that match the names of the row.</summary>
    Email = 5,

    /// <summary>Names of companies.</summary>
    Company = 6,

    /// <summary>Names of cities.</summary>
    City = 7,

    /// <summary>Countries that match the cities of the row.</summary>
    Country = 8,

    /// <summary>Streets with a number.</summary>
    Street = 9,

    /// <summary>Telephone numbers.</summary>
    Phone = 10,

    /// <summary>A few words.</summary>
    Words = 11,

    /// <summary>Numbers of a range.</summary>
    Number = 12,

    /// <summary>Dates of a range.</summary>
    Date = 13,

    /// <summary>Times of day.</summary>
    Time = 14,

    /// <summary>True or false.</summary>
    Boolean = 15,

    /// <summary>Values of a list.</summary>
    Choice = 16,

    /// <summary>Keys of another table.</summary>
    Reference = 17,

    /// <summary>Random identifiers.</summary>
    Identifier = 18,

    /// <summary>No value.</summary>
    Empty = 19,
}
