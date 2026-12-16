// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A clipped exclusion interval with an optional retained row for ties.</summary>
/// <param name="Start">First omitted position.</param>
/// <param name="End">First position after the gap.</param>
/// <param name="Keep">Retained position, or minus one.</param>
internal readonly record struct SqlFrameGap(int Start, int End, int Keep)
{
    /// <summary>Gets the number of excluded rows.</summary>
    internal int Count => End - Start - (Keep >= 0 ? 1 : 0);

    /// <summary>Translates a frame position across excluded peers.</summary>
    /// <param name="index">Absolute position before adding the gap.</param>
    /// <returns>Physical index.</returns>
    internal int Map(int index)
    {
        if (index < Start)
        {
            return index;
        }

        return index == Start && Keep >= 0 ? Keep : index + Count;
    }
}
