// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Model;

/// <summary>An entry that uses another one, as it appears in a list.</summary>
/// <param name="Dependent">Entry and its reason.</param>
internal sealed record DependentEntry(DependentModel Dependent)
{
    /// <summary>Gets the entry.</summary>
    internal CatalogItem Item => Dependent.Item;

    /// <summary>Gets the name with the table that contains the entry.</summary>
    internal string Name => Item.Owner is { } owner ? $"{owner}.{Item.Name}" : Item.Name;

    /// <summary>Gets the kind of the entry and how it uses the other one.</summary>
    internal string Detail
    {
        get
        {
            var reason = Dependent.Kind switch
            {
                DependencyKind.ForeignKey => "refers to it",
                DependencyKind.View => "reads it",
                DependencyKind.Default => "default value",
                DependencyKind.Trigger => "runs with it",
                DependencyKind.Routine => "uses it in its code",
                DependencyKind.Inheritance => "is derived from it",
                DependencyKind.Key => "part of a key",
                DependencyKind.Check => "part of a condition",
                DependencyKind.Index => "part of an index",
                _ => "calculated from it",
            };
            return string.IsNullOrWhiteSpace(Dependent.Detail) ? $"{NodeText.Kind(Item.Kind)}, {reason}" : $"{NodeText.Kind(Item.Kind)}, {reason}: {Dependent.Detail}";
        }
    }

    /// <summary>Returns the text that a screen reader speaks.</summary>
    /// <returns>Name and detail.</returns>
    public override string ToString() => $"{Name}, {Detail}";
}
