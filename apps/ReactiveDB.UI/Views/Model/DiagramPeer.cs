// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Model;

/// <summary>Describes a diagram to screen readers. The value is the selected table with its relations, so moving through the diagram reads each table.</summary>
/// <param name="owner">Diagram.</param>
internal sealed class DiagramPeer(DiagramCanvas owner) : ControlAutomationPeer(owner), IValueProvider
{
    /// <summary>Gets a value indicating whether the value cannot be typed.</summary>
    public bool IsReadOnly => true;

    /// <summary>Gets the selected table and the tables that it is related to.</summary>
    public string Value => owner is { Selected: { } box, Scene: { } scene } ? Describe(box, scene) : "No table selected";

    /// <summary>Does nothing, because the value cannot be typed.</summary>
    /// <param name="value">Ignored text.</param>
    /// <exception cref="InvalidOperationException">Always, because the diagram is changed with its own commands.</exception>
    public void SetValue(string? value) => throw new InvalidOperationException("Select a table with the arrow keys.");

    /// <inheritdoc/>
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;

    /// <inheritdoc/>
    protected override string GetLocalizedControlTypeCore() => "diagram";

    /// <inheritdoc/>
    protected override string GetClassNameCore() => nameof(DiagramCanvas);

    /// <inheritdoc/>
    protected override string GetNameCore()
    {
        var name = base.GetNameCore();
        var tables = (owner.Scene?.Boxes.Count ?? 0).ToString("N0", CultureInfo.CurrentCulture);
        return $"{(string.IsNullOrEmpty(name) ? "Diagram" : name)}, {tables} tables, {StatusText.Count(owner.Scene?.Lines.Count ?? 0, "relation")}";
    }

    /// <summary>Describes a table.</summary>
    /// <param name="box">Table.</param>
    /// <param name="scene">Displayed tables.</param>
    /// <returns>Its name, size and related tables.</returns>
    private static string Describe(DiagramBox box, DiagramScene scene)
    {
        var parents = new SortedSet<string>(StringComparer.CurrentCulture);
        var children = new SortedSet<string>(StringComparer.CurrentCulture);
        foreach (var line in scene.Lines)
        {
            if (ReferenceEquals(line.From, box))
            {
                _ = parents.Add(line.To.Title);
            }

            if (ReferenceEquals(line.To, box))
            {
                _ = children.Add(line.From.Title);
            }
        }

        return $"{box.Title}, {StatusText.Count(box.Model.Columns.Count, "column")}{List(", refers to ", parents)}{List(", used by ", children)}";
    }

    /// <summary>Writes the names of related tables.</summary>
    /// <param name="prefix">Text before the names.</param>
    /// <param name="names">Names.</param>
    /// <returns>The text, empty without names.</returns>
    private static string List(string prefix, SortedSet<string> names) => names.Count == 0 ? string.Empty : prefix + string.Join(", ", names);
}
