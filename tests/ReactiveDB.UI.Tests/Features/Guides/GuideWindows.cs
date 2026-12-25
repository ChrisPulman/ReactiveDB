// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>The window sizes and themes that every page must support.</summary>
public static class GuideWindows
{
    /// <summary>Small to large windows.</summary>
    private static readonly (int Width, int Height)[] Sizes = [(640, 420), (1024, 700), (1280, 860), (1920, 1080)];

    /// <summary>Lists small to large windows in both themes.</summary>
    /// <returns>Width, height and theme.</returns>
    public static IEnumerable<(int Width, int Height, string Theme)> All()
    {
        foreach (var (width, height) in Sizes)
        {
            yield return (width, height, nameof(ThemeChoice.Light));
            yield return (width, height, nameof(ThemeChoice.Dark));
        }
    }
}
