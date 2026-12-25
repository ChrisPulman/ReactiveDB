// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Guides;

/// <summary>Names the sources of tests that run everywhere.</summary>
public static class GuideSources
{
    /// <summary>Name of the ReactiveDB engine.</summary>
    internal const string Native = "ReactiveDB";

    /// <summary>Lists ReactiveDB and every available adapter.</summary>
    /// <returns>Names for <see cref="GuideShop.OpenAsync"/>.</returns>
    public static IEnumerable<string> All() => [Native, .. Servers.All()];
}
