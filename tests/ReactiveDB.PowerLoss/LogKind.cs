// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PowerLoss;

/// <summary>Kinds of recorded block requests.</summary>
internal enum LogKind
{
    /// <summary>Data write.</summary>
    Write = 0,

    /// <summary>Cache flush barrier.</summary>
    Flush = 1,

    /// <summary>Discard of a range.</summary>
    Trim = 2,
}
