// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Patterns;

/// <summary>Steps of a compiled regular expression.</summary>
internal enum PatternOperation
{
    /// <summary>Reads one character of a set.</summary>
    Read = 0,

    /// <summary>Continues at two places and prefers the first one.</summary>
    Split = 1,

    /// <summary>Continues at another place.</summary>
    Jump = 2,

    /// <summary>Remembers the present offset for a group.</summary>
    Save = 3,

    /// <summary>Requires the start of a line.</summary>
    LineStart = 4,

    /// <summary>Requires the end of a line.</summary>
    LineEnd = 5,

    /// <summary>Requires the start or end of a word.</summary>
    Boundary = 6,

    /// <summary>Requires a place that is no start or end of a word.</summary>
    NoBoundary = 7,

    /// <summary>Ends with a match.</summary>
    Match = 8,
}
