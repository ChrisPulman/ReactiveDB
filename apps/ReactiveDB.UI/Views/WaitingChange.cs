// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Change of controls that waits until the user has let go.</summary>
/// <param name="Change">Change.</param>
/// <param name="WhileOpen">Whether it does not wait for an open list.</param>
/// <param name="Context">What the change belongs to. The release that it waits for belongs to something else.</param>
internal sealed record WaitingChange(Action Change, bool WhileOpen, ExecutionContext? Context)
{
    /// <summary>Makes the change as a part of the work that has asked for it.</summary>
    internal void Run()
    {
        if (Context is null)
        {
            Change();
            return;
        }

        ExecutionContext.Run(Context, static change => ((Action)change!)(), Change);
    }
}
