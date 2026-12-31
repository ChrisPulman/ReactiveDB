// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stable JSON nesting safety bounds.</summary>
internal static class JsonReadLimits
{
    /// <summary>Default maximum bytes per JSON value.</summary>
    internal const int DefaultObjectBytes = 1024 * 1024;

    /// <summary>Default JSON nesting bound.</summary>
    internal const int DefaultDepth = 64;

    /// <summary>Largest supported configurable JSON nesting bound.</summary>
    internal const int MaximumDepth = 256;
}
