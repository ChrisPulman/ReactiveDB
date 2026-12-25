// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>A section with one text box.</summary>
/// <param name="context">What the section shows.</param>
internal sealed class FakeSection(SectionContext context) : ISection
{
    /// <inheritdoc/>
    public Control View { get; } = new TextBox();

    /// <inheritdoc/>
    public bool IsChanged { get; private set; }

    /// <summary>Gets what the section shows.</summary>
    internal SectionContext Context => context;

    /// <summary>Gets a value indicating whether the user can see the section.</summary>
    internal bool IsShown { get; private set; }

    /// <summary>Gets a value indicating whether the section was released.</summary>
    internal bool IsDisposed { get; private set; }

    /// <summary>Gets or sets a value indicating whether the user allows the section to close.</summary>
    internal bool Allows { get; set; }

    /// <summary>Gets or sets the work that the section ends before it is released.</summary>
    internal Task Cleanup { get; set; } = Task.CompletedTask;

    /// <inheritdoc/>
    public void Focus() => _ = View.Focus();

    /// <inheritdoc/>
    public void Show(bool isVisible) => IsShown = isVisible;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<bool> CanCloseAsync() => ValueTask.FromResult(Allows);

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        IsDisposed = true;
        return new(Cleanup);
    }

    /// <summary>Marks the content as not saved.</summary>
    internal void Change()
    {
        IsChanged = true;
        context.Update();
    }
}
