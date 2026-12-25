// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>A view of a result that remembers whether it was released.</summary>
internal sealed class OtherView : Border, IDisposable
{
    /// <summary>Gets a value indicating whether the owner released the view.</summary>
    internal bool IsDisposed { get; private set; }

    /// <inheritdoc/>
    public void Dispose() => IsDisposed = true;
}
