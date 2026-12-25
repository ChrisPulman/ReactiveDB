// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Guides;

/// <summary>What a column of the answer is made of.</summary>
internal enum FieldShape
{
    /// <summary>One column.</summary>
    Column = 0,

    /// <summary>Two values.</summary>
    Calculation = 1,

    /// <summary>SQL written by the user.</summary>
    Formula = 2,
}
