// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Random access to ascending values.</summary>
internal interface IQuantileInput
{
    /// <summary>Gets an observation by rank or probability.</summary>
    /// <param name="index">Integral rank or probability for a digest.</param>
    /// <returns>Selected cell.</returns>
    object At(decimal index);
}
