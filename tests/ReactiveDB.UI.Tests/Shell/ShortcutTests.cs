// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that features do not take each other's keys.</summary>
public sealed class ShortcutTests
{
    /// <summary>Every shortcut belongs to one command, and those that always work leave the keys of the table rows alone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task BelongToOneCommand() => Interface.RunAsync(static async view =>
    {
        var owners = new Dictionary<string, string>();
        var problems = new List<string>();
        foreach (var command in view.Shell.Commands.All)
        {
            foreach (var gesture in Gestures(command))
            {
                if (!owners.TryAdd(gesture.ToString(), command.Id))
                {
                    problems.Add($"{gesture}: {owners[gesture.ToString()]} and {command.Id}");
                }

                if (command.IsGlobal && TableKeys.Find(gesture.Key, gesture.KeyModifiers, false) is { } id)
                {
                    problems.Add($"{gesture}: {id} and {command.Id}");
                }
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
        await Assert.That(owners).IsNotEmpty();
    });

    /// <summary>Lists the shortcuts of a command.</summary>
    /// <param name="command">Command.</param>
    /// <returns>No, one or two shortcuts.</returns>
    private static IEnumerable<KeyGesture> Gestures(AppCommand command)
    {
        if (command.Gesture is { } first)
        {
            yield return first;
        }

        if (command.OtherGesture is { } second)
        {
            yield return second;
        }
    }
}
