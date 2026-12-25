// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>The memory that the objects of the application use.</summary>
internal interface IObjectMemory
{
    /// <summary>Gets the used bytes, including objects that nothing needs anymore.</summary>
    long Used { get; }

    /// <summary>Gets a number that grows when a complete collection has finished.</summary>
    long Finished { get; }

    /// <summary>Removes unneeded objects while the application keeps running.</summary>
    void Collect();

    /// <summary>Removes unneeded objects and returns all free memory. The application stands still meanwhile, the longer the more objects are in use.</summary>
    void Compact();
}
