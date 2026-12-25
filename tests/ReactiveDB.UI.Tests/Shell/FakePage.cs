// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>A page with one text box.</summary>
/// <param name="name">Title and key.</param>
/// <param name="session">Source, if any.</param>
internal sealed class FakePage(string name, IDataSession? session = null) : IPage
{
    /// <summary>Longest wait for the work that disposal waits for.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Input of the page.</summary>
    private readonly TextBox _input = new();

    /// <inheritdoc/>
    public Control View => Content ?? _input;

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; } = new(new(name, session?.Name ?? string.Empty));

    /// <inheritdoc/>
    public IDataSession? Session => session;

    /// <inheritdoc/>
    public string Key => name;

    /// <inheritdoc/>
    public CatalogItem? Item { get; init; }

    /// <summary>Gets the content instead of the text box, or null.</summary>
    internal Control? Content { get; init; }

    /// <summary>Gets or sets a value indicating whether the user allows the page to close.</summary>
    internal bool Allows { get; set; } = true;

    /// <summary>Gets the number of times the page was asked before closing.</summary>
    internal int Questions { get; private set; }

    /// <summary>Gets the work that disposal waits for, such as a query that has to stop, or null.</summary>
    internal TaskCompletionSource? Closing { get; init; }

    /// <summary>Gets the problem that disposal ends with.</summary>
    internal Exception? Failure { get; init; }

    /// <summary>Gets or sets the problem that the question before closing ends with.</summary>
    internal Exception? Doubt { get; set; }

    /// <summary>Gets a value indicating whether the page has been released.</summary>
    internal bool IsDisposed { get; private set; }

    /// <summary>Gets the keys that the page received.</summary>
    internal List<Key> Keys { get; } = [];

    /// <inheritdoc/>
    public void Focus() => _ = _input.Focus();

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        Keys.Add(key);
        return key is Avalonia.Input.Key.F5;
    }

    /// <inheritdoc/>
    public ValueTask<bool> CanCloseAsync()
    {
        Questions++;
        return Doubt is null ? ValueTask.FromResult(Allows) : ValueTask.FromException<bool>(Doubt);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        IsDisposed = true;
        Title.Dispose();

        // A check that fails before it completes this work must not wait for ever.
        await (Closing?.Task ?? Task.CompletedTask).WaitAsync(Limit);
        await (Failure is null ? Task.CompletedTask : Task.FromException(Failure));
    }
}
