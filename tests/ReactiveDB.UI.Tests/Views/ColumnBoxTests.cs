// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the input for the name of a column.</summary>
public sealed class ColumnBoxTests
{
    /// <summary>A complete name is that column, also when an earlier one starts with it, and a part of a name finds the first column that has it.</summary>
    /// <param name="typed">Typed text.</param>
    /// <param name="expected">Chosen column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ID", "id")]
    [Arguments("id", "id")]
    [Arguments("Id_", "id_card")]
    [Arguments("car", "id_card")]
    [Arguments("am", "name")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CompletesNames(string typed, string expected) => Interface.RunAsync(async _ =>
    {
        List<string> names = ["id_card", "id", "name"];
        var chosen = 0;
        var box = ColumnBox.Create(names, 0, column => chosen = column);
        var window = new Window { Content = box };
        window.Show();
        window.UpdateLayout();
        var input = Interface.Find<TextBox>(box);
        await Assert.That(input.Focus()).IsTrue();
        input.SelectAll();
        Interface.Type(box, typed);
        Interface.Press(box, PhysicalKey.Enter);
        await Assert.That(box.Text).IsEqualTo(expected);
        await Assert.That(chosen).IsEqualTo(names.IndexOf(expected));
        window.Close();
    });
}
