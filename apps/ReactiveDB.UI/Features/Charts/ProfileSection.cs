// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Features.Charts;

/// <summary>Describes the values of every column of a table or view.</summary>
/// <param name="view">Content.</param>
internal sealed class ProfileSection(ProfileView view) : ISection
{
    /// <inheritdoc/>
    public Control View => view;

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => view.Areas;

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        view.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => view.FocusList();

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers) => modifiers is KeyModifiers.None && view.HandleKey(key);

    /// <summary>Creates the section of a table or view.</summary>
    /// <param name="context">Table or view.</param>
    /// <returns>The section, which starts to read a part of the rows.</returns>
    internal static ProfileSection Create(SectionContext context) =>
        new(ProfileView.Create(context.Shell, async token => ProfileTarget.Of(context.Session, await context.Session.DescribeAsync(context.Item!, token).ConfigureAwait(false)), true));
}
