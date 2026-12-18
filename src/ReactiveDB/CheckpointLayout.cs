// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Selects the on-disk representation of a staged checkpoint or segment.</summary>
internal enum CheckpointLayout
{
    /// <summary>Digest-framed JSON.</summary>
    Legacy = 0,

    /// <summary>Version-one 4 KiB <c>RDBPAGE1</c> pages.</summary>
    Paged = 1,

    /// <summary>Format generation 3 <c>RDBRX003</c> 16 KiB pages.</summary>
    Format3 = 2,
}
