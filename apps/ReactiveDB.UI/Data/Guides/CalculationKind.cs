// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Calculations with two values.</summary>
internal enum CalculationKind
{
    /// <summary>The first value multiplied by the second.</summary>
    Multiply = 0,

    /// <summary>The first value divided by the second. A division by zero gives no value.</summary>
    Divide = 1,

    /// <summary>The sum of both values.</summary>
    Add = 2,

    /// <summary>The first value without the second.</summary>
    Subtract = 3,

    /// <summary>The first value as a percentage of the second.</summary>
    Percent = 4,

    /// <summary>Both values as text with a space between them.</summary>
    Join = 5,

    /// <summary>Whole days from the first date to the second.</summary>
    Days = 6,
}
