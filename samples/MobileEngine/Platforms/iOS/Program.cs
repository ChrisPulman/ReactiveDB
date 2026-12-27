// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if IOS
using UIKit;

namespace MobileEngine;

/// <summary>Native iPhone and iPad application entry point.</summary>
internal static class Program
{
    /// <summary>Starts UIKit.</summary>
    /// <param name="args">Launch arguments.</param>
    private static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}

#endif
