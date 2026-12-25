// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Creates buttons and menu items that run registered commands, so that names, shortcuts and conditions are the same everywhere.</summary>
/// <param name="shell">Application.</param>
/// <param name="target">Gets what the commands act on.</param>
internal sealed class CommandButtons(AppShell shell, Func<CommandTarget> target)
{
    /// <summary>Buttons whose state can change, and whether their text can too.</summary>
    private readonly List<(Button Button, AppCommand Command, bool HasTitle)> _buttons = [];

    /// <summary>Creates a button.</summary>
    /// <param name="id">Command identifier.</param>
    /// <param name="text">Short text, or null for the name of the command, which can depend on the rows.</param>
    /// <returns>The button.</returns>
    /// <exception cref="InvalidOperationException">The command is not registered.</exception>
    internal Button Create(string id, string? text = null)
    {
        var command = shell.Commands.Find(id) ?? throw new InvalidOperationException($"The command \"{id}\" is not registered.");
        var keys = TableKeys.For(id) is { } gesture ? Gestures.Text(gesture) : command.Keys;
        var button = Build.Action(text ?? command.Title, keys.Length == 0 ? command.Tip : $"{command.Tip} ({keys})", () => Run(command));
        _buttons.Add((button, command, text is null));
        return button;
    }

    /// <summary>Creates menu items for the commands that apply now. Commands that are not registered belong to features that are not present.</summary>
    /// <param name="ids">Command identifiers in order. An empty one separates groups.</param>
    /// <returns>The items.</returns>
    internal List<Control> Menu(params ReadOnlySpan<string> ids)
    {
        var items = new List<Control>();
        var present = target();
        var separates = false;
        foreach (var id in ids)
        {
            separates |= id.Length == 0 && items.Count != 0;
            if (id.Length == 0 || shell.Commands.Find(id) is not { } command || !command.IsReady(present))
            {
                continue;
            }

            if (separates)
            {
                items.Add(new Separator());
                separates = false;
            }

            // The menu closes first, so that it does not take the keyboard back from an input that the command opens.
            var item = Build.Command(
                Build.Shown(command.TitleOf(present)),
                () => Avalonia.Threading.Dispatcher.UIThread.Post(RunLater, command, Avalonia.Threading.DispatcherPriority.Input));
            item.InputGesture = TableKeys.For(id) ?? command.Gesture;
            if (command.Tip.Length != 0)
            {
                ToolTip.SetTip(item, command.Tip);
            }

            items.Add(item);
        }

        return items;
    }

    /// <summary>Reads the names and conditions of the commands again.</summary>
    internal void Update()
    {
        var present = target();
        foreach (var (button, command, hasTitle) in _buttons)
        {
            button.IsEnabled = command.IsReady(present);
            button.Content = hasTitle ? Build.Shown(command.TitleOf(present)) : button.Content;
        }
    }

    /// <summary>Runs a command that was chosen in a menu.</summary>
    /// <param name="command">Command.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void RunLater(object? command) => Run((AppCommand)command!);

    /// <summary>Runs a command. Failures are published.</summary>
    /// <param name="command">Command.</param>
    private void Run(AppCommand command) => _ = shell.Commands.RunAsync(command, target());
}
