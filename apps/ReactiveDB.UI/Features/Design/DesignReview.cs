// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Shows the statements of a change and runs them.</summary>
internal sealed class DesignReview
{
    /// <summary>Space between the parts of the dialog.</summary>
    private const double PartGap = 12;

    /// <summary>Description of the change.</summary>
    private readonly ReviewRequest _request;

    /// <summary>Content of the dialog.</summary>
    private readonly StackPanel _body = new() { Spacing = PartGap };

    /// <summary>What the steps do to the rows.</summary>
    private readonly TextBlock _consequences = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Which word search indexes the steps delete.</summary>
    private readonly TextBlock _losses = Build.Text(string.Empty, Palette.Danger);

    /// <summary>Holds the list of steps.</summary>
    private readonly ContentControl _list = new();

    /// <summary>Steps that will run.</summary>
    private IReadOnlyList<DesignStep> _steps;

    /// <summary>What the steps and the other steps delete besides rows, or empty texts.</summary>
    private (string Steps, string Other) _lost = (string.Empty, string.Empty);

    /// <summary>Whether a failed script can have left some of its steps.</summary>
    private bool _isPartial;

    /// <summary>Initializes a new instance of the <see cref="DesignReview"/> class.</summary>
    /// <param name="request">Description of the change.</param>
    private DesignReview(ReviewRequest request)
    {
        _request = request;
        _steps = request.Steps;
    }

    /// <summary>Gets the script of the steps.</summary>
    private string Script => _request.Session.Dialect.Script(_steps);

    /// <summary>Shows the steps and runs them when a person agrees.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="request">Description of the change.</param>
    /// <returns>Whether every step succeeded.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<bool> ShowAsync(AppShell shell, ReviewRequest request) => new DesignReview(request).ShowAsync(shell);

    /// <summary>Reports whether a step deletes data.</summary>
    /// <param name="steps">Steps.</param>
    /// <returns>Whether one does.</returns>
    internal static bool LosesData(IReadOnlyList<DesignStep> steps)
    {
        foreach (var step in steps)
        {
            if (step.LosesData)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether steps write a table again.</summary>
    /// <param name="steps">Steps.</param>
    /// <returns>Whether one does.</returns>
    private static bool Replaces(IReadOnlyList<DesignStep> steps)
    {
        foreach (var step in steps)
        {
            if (step.Replaces is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Describes how many steps there are and what they do to the rows.</summary>
    /// <param name="steps">Steps.</param>
    /// <returns>One or two sentences.</returns>
    private static string Describe(IReadOnlyList<DesignStep> steps)
    {
        var rewrites = false;
        foreach (var step in steps)
        {
            rewrites |= step.RewritesRows;
        }

        var count = steps.Count == 1 ? "1 step." : $"{steps.Count:N0} steps, in this order.";
        return rewrites ? $"{count} Going through every row can take long in a large table, and others may have to wait." : count;
    }

    /// <summary>Shows the dialog and runs the steps.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>Whether every step succeeded.</returns>
    private async Task<bool> ShowAsync(AppShell shell)
    {
        if (!await CanShowAsync(shell))
        {
            return false;
        }

        AddText(_request.Text, Palette.Text);
        AddText(_request.Warning, Palette.Danger);
        AddChoice();
        using var ready = new StateSignal<bool>(_request.TypeToConfirm is null);
        var start = AddConfirmation(ready);
        _body.Children.AddRange([_losses, _consequences, _list]);
        ShowSteps();

        var edits = false;
        var open = shell.OpenEditor;
        List<Control> extra = [Build.Action("Copy SQL", "Copy the whole script", () => CopyAsync().Watch())];
        if (open is not null)
        {
            extra.Add(Build.Action("Open in editor", "Close this dialog and continue with the script", () =>
            {
                edits = true;
                shell.Dialogs.Dismiss();
            }));
        }

        var options = new DialogOptions
        {
            IsWide = true,
            IsDanger = _request.IsDanger || start is not null,
            Ready = ready,
            Extra = extra,
            Start = start,
            Loss = WorkRequest.Repeat,

            // The Enter key runs steps that keep everything, and otherwise takes a decision.
            StartsOnClose = NeedsDecision(),
        };
        var done = await shell.Dialogs.ShowAsync(_request.Title, _body, _request.Action, (progress, token) => RunAsync(shell, progress, token), options);
        if (!done && _isPartial)
        {
            await shell.RefreshAsync(_request.Session);
            await (_request.Reload?.Invoke() ?? Task.CompletedTask);
        }

        if (edits)
        {
            open!(_request.Session, Script, null);
        }

        return done;
    }

    /// <summary>Reports whether the steps lose something or have a warning.</summary>
    /// <returns>Whether the person has to decide about them.</returns>
    private bool NeedsDecision() => _request.IsDanger || _request.Warning.Length != 0 || _lost.Steps.Length != 0 || LosesData(_steps);

    /// <summary>Reads what the dialog shows, and asks the question that comes before it.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>Whether the dialog can open.</returns>
    private async Task<bool> CanShowAsync(AppShell shell) => await FindLostAsync(shell) && (_request.Question is not { } ask || await ask());

    /// <summary>Finds the word search indexes that the steps delete.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>Whether they are known.</returns>
    private async Task<bool> FindLostAsync(AppShell shell)
    {
        if (!Replaces(_request.Steps) && !Replaces(_request.OtherSteps))
        {
            return true;
        }

        (var succeeded, _lost) = await shell.Work.RunAsync("Checking word search indexes", async token => (
            await FullTextIndex.LostAsync(_request.Session, _request.Steps, token).ConfigureAwait(false),
            await FullTextIndex.LostAsync(_request.Session, _request.OtherSteps, token).ConfigureAwait(false)));
        return succeeded;
    }

    /// <summary>Runs the steps and remembers whether a failure left some of them.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="progress">Receives the step that runs.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>Completion of the script.</returns>
    private async Task RunAsync(AppShell shell, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        try
        {
            await DesignChange.RunAsync(shell, _request.Session, _steps, _request.Run, progress, cancellationToken);
        }
        catch
        {
            _isPartial |= !DesignChange.IsUndone(_request.Session, _steps);
            throw;
        }
    }

    /// <summary>Adds the choice between the steps and the other steps.</summary>
    private void AddChoice()
    {
        if (_request.OtherText.Length == 0)
        {
            return;
        }

        var choice = new CheckBox { Content = Build.Text(_request.OtherText) };
        Avalonia.Automation.AutomationProperties.SetName(choice, _request.OtherText);
        choice.IsCheckedChanged += (_, _) =>
        {
            _steps = choice.IsChecked == true ? _request.OtherSteps : _request.Steps;
            ShowSteps();
        };
        _body.Children.Add(choice);
    }

    /// <summary>Adds the field for the name of what is deleted.</summary>
    /// <param name="ready">Receives whether the name is complete.</param>
    /// <returns>Gives the field the focus, or null when nothing has to be typed.</returns>
    private Action? AddConfirmation(StateSignal<bool> ready)
    {
        if (_request.TypeToConfirm is not { } name)
        {
            return null;
        }

        var input = new TextBox();
        input.TextChanged += (_, _) => ready.Value = string.Equals(input.Text?.Trim(), name, StringComparison.Ordinal);
        _body.Children.Add(Build.Field($"Type {name} to confirm that its data is deleted", input));
        return () => _ = input.Focus();
    }

    /// <summary>Shows the steps that will run.</summary>
    private void ShowSteps()
    {
        _losses.Text = ReferenceEquals(_steps, _request.Steps) ? _lost.Steps : _lost.Other;
        _losses.IsVisible = _losses.Text.Length != 0;
        _consequences.Text = Describe(_steps);
        _list.Content = StepList.Create(_steps);
    }

    /// <summary>Adds a paragraph.</summary>
    /// <param name="text">Text, or an empty one for no paragraph.</param>
    /// <param name="key">Color.</param>
    private void AddText(string text, string key)
    {
        if (text.Length != 0)
        {
            _body.Children.Add(Build.Text(text, key));
        }
    }

    /// <summary>Copies the script.</summary>
    /// <returns>Completion of the copy.</returns>
    private Task CopyAsync() => TopLevel.GetTopLevel(_body)?.Clipboard is { } clipboard ? clipboard.SetTextAsync(Script) : Task.CompletedTask;
}
