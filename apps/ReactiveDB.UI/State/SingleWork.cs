// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Work that runs only once at a time, such as the review behind a button. Whoever asks for it again meanwhile waits for it, so that its dialog takes the keyboard.</summary>
/// <param name="steps">Steps of the user.</param>
internal sealed class SingleWork(UserSteps steps)
{
    /// <summary>Latest work.</summary>
    private Task _running = Task.CompletedTask;

    /// <summary>Course of events that it belongs to, or null.</summary>
    private object? _course;

    /// <summary>Gets a value indicating whether the work runs.</summary>
    internal bool IsRunning => !_running.IsCompleted;

    /// <summary>Starts the work, or joins the one that runs already.</summary>
    /// <param name="work">Work.</param>
    /// <returns>Completion of the work that runs.</returns>
    internal Task RunAsync(Func<Task> work)
    {
        if (IsRunning)
        {
            steps.Continue(_course);
            return _running;
        }

        _course = steps.Course;
        return _running = work();
    }
}
