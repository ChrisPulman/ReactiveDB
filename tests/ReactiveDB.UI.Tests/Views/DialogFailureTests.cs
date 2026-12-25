// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Features.Transfer;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the message that a dialog shows after its answer was refused.</summary>
public sealed class DialogFailureTests
{
    /// <summary>The message disappears when the user chooses another value, because it speaks about the earlier one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChoiceHidesFailure() => Interface.RunAsync(static async view =>
    {
        const string refusal = "Choose another table.";
        var spec = new FormSpec("Choose", "Use", [FormField.Choice("table", "Table", new("Customers", "customers"), new("Orders", "orders"))])
        {
            Submit = static (_, _, _) => Task.FromException(new InputException(refusal)),
        };
        var answer = FormDialog.ShowAsync(view.Shell, spec);
        Interface.Click(view.Shell.Dialogs, "Use");
        await Interface.UntilAsync(() => FormKeys.Shows(view, refusal));
        _ = Interface.Find<ComboBox>(view.Shell.Dialogs).Focus();
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(FormKeys.Shows(view, refusal)).IsFalse();
        Interface.Click(view.Shell.Dialogs, "Cancel");
        await Assert.That(await answer).IsNull();
    });
}
