// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Host-controlled decoded CSV limits.</summary>
internal sealed partial record SqlFileOptions
{
    /// <summary>Gets the maximum decoded characters in one logical record.</summary>
    internal int MaxRecordCharacters { get; init; } = int.MaxValue;

    /// <summary>Gets the maximum field characters retained for replay.</summary>
    internal long MaxBufferedCharacters { get; init; } = long.MaxValue;
}
