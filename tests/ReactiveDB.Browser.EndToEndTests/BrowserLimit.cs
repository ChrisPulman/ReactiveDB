// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Core.Interfaces;

namespace ReactiveDB.Browser.EndToEndTests;

/// <summary>Bounds the number of browsers that run at the same time. Each one uses several processes.</summary>
[System.Diagnostics.DebuggerDisplay("{Limit}")]
public sealed class BrowserLimit : IParallelLimit
{
    /// <summary>Browsers at the same time.</summary>
    private const int Maximum = 4;

    /// <inheritdoc/>
    public int Limit => Maximum;
}
