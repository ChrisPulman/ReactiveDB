// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Guides;

/// <summary>What a task needs a column for. It decides which columns are offered and which one comes first.</summary>
internal enum ColumnUse
{
    /// <summary>Any column.</summary>
    Any = 0,

    /// <summary>Numbers, those that are no keys first.</summary>
    Number = 1,

    /// <summary>Dates with or without a time.</summary>
    Date = 2,

    /// <summary>Texts of any length.</summary>
    Text = 3,

    /// <summary>Values that form groups, those with few different values first.</summary>
    Group = 4,

    /// <summary>Values that put rows into an order, dates first.</summary>
    Order = 5,

    /// <summary>Values that identify rows, keys first.</summary>
    Key = 6,

    /// <summary>Whole numbers.</summary>
    Whole = 7,

    /// <summary>JSON documents, or texts that can hold them.</summary>
    Document = 8,

    /// <summary>Points, lines and areas.</summary>
    Shape = 9,

    /// <summary>Lists of numbers with a fixed length.</summary>
    Vector = 10,

    /// <summary>Degrees north of the equator.</summary>
    Latitude = 11,

    /// <summary>Degrees east of Greenwich.</summary>
    Longitude = 12,

    /// <summary>Points, or the degrees north of a position whose degrees east are in another column.</summary>
    Position = 13,

    /// <summary>Shapes, those that seem to be areas first.</summary>
    Area = 14,

    /// <summary>Shapes, those that seem to be lines first.</summary>
    Route = 15,

    /// <summary>Values that make one row better than another: amounts first, then dates.</summary>
    Merit = 16,
}
