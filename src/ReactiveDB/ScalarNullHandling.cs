// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Controls whether a scalar callback is invoked when an argument is null.</summary>
public enum ScalarNullHandling
{
    /// <summary>Returns null without invoking the callback if any argument is null.</summary>
    Strict = 0,

    /// <summary>Invokes the callback with null arguments.</summary>
    CalledOnNull = 1,
}
