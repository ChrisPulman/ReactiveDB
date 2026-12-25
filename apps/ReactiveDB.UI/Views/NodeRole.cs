// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>What an explorer row stands for.</summary>
internal enum NodeRole
{
    /// <summary>A source or catalog entry.</summary>
    Entry = 0,

    /// <summary>Tells that children are being read.</summary>
    Loading = 1,

    /// <summary>Tells why children are missing and offers to read them again.</summary>
    Failure = 2,

    /// <summary>Tells that there are no children.</summary>
    Empty = 3,
}
