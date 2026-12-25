// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Reasons for which a relational source rejects a row.</summary>
internal enum ServerFault
{
    /// <summary>The error is not about the data.</summary>
    None = 0,

    /// <summary>A key or unique value exists already.</summary>
    Duplicate = 1,

    /// <summary>A required value is missing.</summary>
    Required = 2,

    /// <summary>A reference to another table is violated.</summary>
    Reference = 3,

    /// <summary>A row condition is violated.</summary>
    Check = 4,

    /// <summary>Text or bytes exceed the length of the column.</summary>
    TooLong = 5,

    /// <summary>A number or date exceeds the range of the column.</summary>
    OutOfRange = 6,

    /// <summary>A value has another type than the column.</summary>
    Invalid = 7,

    /// <summary>The message of the source explains the reason, for example the message of a trigger.</summary>
    Other = 8,
}
