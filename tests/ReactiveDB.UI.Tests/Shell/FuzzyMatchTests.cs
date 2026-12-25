// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks the order of search results.</summary>
public sealed class FuzzyMatchTests
{
    /// <summary>Letters must appear in order, regardless of case.</summary>
    /// <param name="text">Searched text.</param>
    /// <param name="typed">Typed letters.</param>
    /// <param name="matches">Whether it is found.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("New query", "nq", true)]
    [Arguments("New query", "QUERY", true)]
    [Arguments("New query", "yq", false)]
    [Arguments("New query", "", true)]
    [Arguments("", "n", false)]
    public async Task FindsLettersInOrder(string text, string typed, bool matches) =>
        await Assert.That(FuzzyMatch.Score(typed, text) != FuzzyMatch.None).IsEqualTo(matches);

    /// <summary>A command is found by the name that does not mention its target and by the words of its description, but not by scattered letters of the description.</summary>
    /// <param name="typed">Typed letters.</param>
    /// <param name="matches">Whether it is found.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("close shop", true)]
    [Arguments("close source", true)]
    [Arguments("pages", true)]
    [Arguments("its PAG", true)]
    [Arguments("ages", false)]
    [Arguments("pgs", false)]
    public async Task FindsOtherNames(string typed, bool matches)
    {
        var entry = new PaletteEntry("Close shop", string.Empty, Icons.Command, static () => Task.CompletedTask) { OtherTitle = "Close source", Tip = "Close the source and its pages" };
        await Assert.That(entry.Score(typed) != FuzzyMatch.None).IsEqualTo(matches);
    }

    /// <summary>A whole word at the start ranks above scattered letters.</summary>
    /// <param name="better">Expected first result.</param>
    /// <param name="worse">Expected second result.</param>
    /// <param name="typed">Typed letters.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Export every row", "Go to the next page", "exp")]
    [Arguments("orders", "order_lines", "orders")]
    [Arguments("New query", "Connect to a server", "ne")]
    [Arguments("Back up", "Go to the previous page", "bu")]
    public async Task RanksCloserMatchesFirst(string better, string worse, string typed) =>
        await Assert.That(FuzzyMatch.Score(typed, better)).IsGreaterThan(FuzzyMatch.Score(typed, worse));
}
