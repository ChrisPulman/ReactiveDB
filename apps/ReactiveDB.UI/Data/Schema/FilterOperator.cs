// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Conditions offered without SQL.</summary>
internal enum FilterOperator
{
    /// <summary>Equal to the value.</summary>
    Equal = 0,

    /// <summary>Different from the value.</summary>
    NotEqual = 1,

    /// <summary>Less than the value.</summary>
    Less = 2,

    /// <summary>Less than or equal to the value.</summary>
    LessOrEqual = 3,

    /// <summary>Greater than the value.</summary>
    Greater = 4,

    /// <summary>Greater than or equal to the value.</summary>
    GreaterOrEqual = 5,

    /// <summary>Text contains the value, ignoring case.</summary>
    Contains = 6,

    /// <summary>Text starts with the value, ignoring case.</summary>
    StartsWith = 7,

    /// <summary>Text ends with the value, ignoring case.</summary>
    EndsWith = 8,

    /// <summary>The value is missing.</summary>
    IsEmpty = 9,

    /// <summary>The value is present.</summary>
    IsNotEmpty = 10,

    /// <summary>Equal to one of several values.</summary>
    OneOf = 11,

    /// <summary>Between two values, including both.</summary>
    Between = 12,
}
