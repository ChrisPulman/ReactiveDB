// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Shell;

/// <summary>Platform-dependent canonical-path comparison.</summary>
public static class ShellPaths
{
    /// <summary>Chooses a canonical-path comparer without requiring a particular host OS.</summary>
    /// <param name="windows">Whether paths follow Windows casing semantics.</param>
    /// <returns>The platform path comparer.</returns>
    public static StringComparer Comparer(bool windows) => windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
