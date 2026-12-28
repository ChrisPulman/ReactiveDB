// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounds stalled tests while allowing concurrent framework suites to share a busy host.</summary>
internal static class TestHangGuard
{
    /// <summary>Maximum lifetime in seconds for correctness checks, rather than timing assertions.</summary>
    internal const int Seconds = 300;

    /// <summary>Maximum lifetime in milliseconds for test attributes.</summary>
    internal const int Milliseconds = Seconds * 1000;

    /// <summary>Gets the shared correctness-test deadline.</summary>
    internal static TimeSpan Duration => TimeSpan.FromSeconds(Seconds);
}
