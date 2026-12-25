// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Describes a chart and the selected mark to assistive technology.</summary>
/// <param name="owner">Chart.</param>
internal sealed class ChartPeer(ChartView owner) : ControlAutomationPeer(owner), IValueProvider
{
    /// <inheritdoc/>
    public bool IsReadOnly => true;

    /// <inheritdoc/>
    public string Value => owner.SelectionText;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void SetValue(string? value) => throw new InvalidOperationException("A chart only shows values.");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override string GetClassNameCore() => nameof(ChartView);

    /// <inheritdoc/>
    protected override string GetNameCore() => owner.Model is { } model ? ChartInfo.Describe(model) : "Chart";

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override string GetHelpTextCore() => "Use the arrow keys to read the values, plus and minus to zoom, and 0 to show everything.";
}
