// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Describes a map to screen readers. The value is the selected shape, so moving through the shapes reads each of them.</summary>
/// <param name="owner">Map.</param>
internal sealed class MapPeer(MapView owner) : ControlAutomationPeer(owner), IValueProvider
{
    /// <summary>Gets a value indicating whether the map cannot be changed.</summary>
    public bool IsReadOnly => true;

    /// <summary>Gets the values of the selected shape.</summary>
    public string Value => owner.Selected is { } shape ? owner.Describe(shape, ", ") : "Nothing is selected";

    /// <summary>Does nothing, because a map only shows data.</summary>
    /// <param name="value">New text.</param>
    /// <exception cref="NotSupportedException">A map cannot be changed.</exception>
    public void SetValue(string? value) => throw new NotSupportedException("A map cannot be changed.");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override string GetClassNameCore() => nameof(MapView);

    /// <inheritdoc/>
    protected override string GetNameCore() => $"Map, {MapText.Summary(owner.Layer)}";
}
