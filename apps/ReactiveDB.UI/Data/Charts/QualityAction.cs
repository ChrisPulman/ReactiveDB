// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Rows that explain a hint.</summary>
internal enum QualityAction
{
    /// <summary>The hint needs no rows.</summary>
    None = 0,

    /// <summary>Rows without a value.</summary>
    Missing = 1,

    /// <summary>Values that more than one row has.</summary>
    Repeated = 2,

    /// <summary>Rows with very small or very large values.</summary>
    Outside = 3,
}
