// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>A page or section whose rows other features can use.</summary>
internal interface IRowsOwner
{
    /// <summary>Gets the visible rows, or null when there are none.</summary>
    RowsOffer? Offer { get; }
}
