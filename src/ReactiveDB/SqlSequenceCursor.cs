// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Transaction-local working copy for a run of consecutive allocations.</summary>
/// <param name="name">Counter name.</param>
/// <param name="sequence">State before the first allocation.</param>
internal sealed class SqlSequenceCursor(string name, SqlSequence sequence)
{
    /// <summary>Gets the identifier to update on flush.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets or sets the pending sequence state.</summary>
    internal SqlSequence Sequence { get; set; } = sequence;
}
