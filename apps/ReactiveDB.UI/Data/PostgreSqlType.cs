// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Fixed identifiers of PostgreSQL types that are decoded by the application.</summary>
internal enum PostgreSqlType : uint
{
    /// <summary>No type.</summary>
    None = 0,

    /// <summary>True or false.</summary>
    Boolean = 16,

    /// <summary>Unbounded bytes.</summary>
    Binary = 17,

    /// <summary>Catalog name.</summary>
    Name = 19,

    /// <summary>64-bit integer.</summary>
    Long = 20,

    /// <summary>16-bit integer.</summary>
    Small = 21,

    /// <summary>32-bit integer.</summary>
    Integer = 23,

    /// <summary>Unbounded text.</summary>
    Text = 25,

    /// <summary>JSON text.</summary>
    Json = 114,

    /// <summary>32-bit binary floating point.</summary>
    Single = 700,

    /// <summary>64-bit binary floating point.</summary>
    Double = 701,

    /// <summary>Text padded to a length.</summary>
    Fixed = 1042,

    /// <summary>Text with a largest length.</summary>
    Varying = 1043,

    /// <summary>Calendar date.</summary>
    Date = 1082,

    /// <summary>Time of day, including midnight at the end of a day.</summary>
    Time = 1083,

    /// <summary>Date and time.</summary>
    Timestamp = 1114,

    /// <summary>Date and time in UTC.</summary>
    Instant = 1184,

    /// <summary>Months, days and time.</summary>
    Interval = 1186,

    /// <summary>Exact number of any size.</summary>
    Numeric = 1700,

    /// <summary>UUID identifier.</summary>
    Identifier = 2950,

    /// <summary>JSON in binary form.</summary>
    BinaryJson = 3802,
}
