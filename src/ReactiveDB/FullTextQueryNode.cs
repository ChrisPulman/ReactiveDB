// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A parsed search expression, independent of SQL and document analysis.</summary>
/// <param name="Kind">Kind.</param>
/// <param name="Text">Text.</param>
/// <param name="Left">Left.</param>
/// <param name="Right">Right.</param>
internal sealed record FullTextQueryNode(string Kind, string Text, FullTextQueryNode? Left, FullTextQueryNode? Right)
{
    /// <summary>Gets the height of this syntax subtree.</summary>
    internal int Height { get; } = 1 + Math.Max(Left?.Height ?? 0, Right?.Height ?? 0);
}
