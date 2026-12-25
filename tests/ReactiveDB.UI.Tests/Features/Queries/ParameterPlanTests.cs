// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Charts;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Tests.Views.Charts;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Tests.Features.Queries;

/// <summary>Checks plans of queries with parameters. The sources explain a query only with the values.</summary>
public sealed class ParameterPlanTests
{
    /// <summary>Creates a table with rows.</summary>
    private const string Items = "CREATE TABLE items (id INTEGER, name VARCHAR(10)); INSERT INTO items VALUES (1, 'a'), (2, 'b'), (3, 'c')";

    /// <summary>Lists every kind of source with SQL.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Sources() => QueryWindow.Sources();

    /// <summary>The command asks for the values, and uses the known ones after a run. The plan beside the result has them too.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PlanHasTheValues(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        var mark = window.Page.Session.Adapter is QueryWindow.Native ? '$' : '@';
        window.Press($"SELECT name FROM items WHERE id - {mark}low > 1", PhysicalKey.X, RawInputModifiers.Control | RawInputModifiers.Shift);
        await AnswerAsync(window, $"Value of {mark}low");
        await Interface.UntilAsync(() => window.Shell.Pages.Current is PlanPage);
        await CheckAsync(Interface.Find<PlanView>(window.View, static control => control.IsEffectivelyVisible));

        window.Shell.Pages.Activate(window.Page);
        Interface.Press(window.View, PhysicalKey.F5);
        await AnswerAsync(window, $"Value of {mark}low");
        _ = await window.FinishAsync();
        await CheckAsync(ChartWindow.Choose<PlanView>(window.View, ChartsFeature.PlanTitle));
        Interface.Press(window.View, PhysicalKey.X, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Interface.UntilAsync(() => window.Shell.Pages.Current is PlanPage);
        await Assert.That(window.Shell.Dialogs.IsOpen).IsFalse();
    });

    /// <summary>Values are written in the words of the source, and only in the place of parameters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValuesReplaceParameters()
    {
        const long number = -4;
        await using var session = SourceFactory.CreateMemory(1);
        var values = new Dictionary<string, object?> { ["a"] = number, ["b"] = "it's", ["c"] = null };
        await Assert.That(CodeValues.Write(session, "SELECT 1 -$a, $b, '$a', $c, $other -- $a", values)).IsEqualTo("SELECT 1 -(-4), 'it''s', '$a', NULL, $other -- $a");
        await Assert.That(CodeValues.Write(session, "SELECT $a", null)).IsEqualTo("SELECT $a");
    }

    /// <summary>Enters a negative value, whose sign must not become a comment.</summary>
    /// <param name="window">Application.</param>
    /// <param name="name">Accessible name of the input.</param>
    /// <returns>Completion when the form is closed.</returns>
    private static async Task AnswerAsync(QueryWindow window, string name)
    {
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Interface.Find<TextBox>(window.View, input => AutomationProperties.GetName(input) == name).Text = "-1";
        await window.AnswerAsync("Run");
    }

    /// <summary>Waits for a plan and measures it.</summary>
    /// <param name="plan">View of the plan.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task CheckAsync(PlanView plan)
    {
        await Interface.UntilAsync(() => !plan.IsBusy);
        await Assert.That(plan.Plan).IsNotNull();
        await Assert.That(plan.Steps.ItemCount).IsGreaterThan(0);
    }
}
