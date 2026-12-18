// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Controls whether a scalar delegate receives null arguments.</summary>
internal enum ScalarNullHandling
{
    /// <summary>Return null without invoking the delegate if an argument is null.</summary>
    Strict = 0,

    /// <summary>Invoke the delegate with null arguments.</summary>
    CalledOnNull = 1,
}
