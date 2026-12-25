// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.ExceptionServices;
using Avalonia.Threading;

namespace ReactiveDB.UI.Views;

/// <summary>Reports the errors of work that a control starts and does not wait for.</summary>
internal static class IgnoredTaskExtensions
{
    /// <summary>Watches work.</summary>
    /// <param name="task">Work.</param>
    extension(Task task)
    {
        /// <summary>Passes an unexpected error on to the interface thread, where the application shows it. Otherwise nobody would see it.</summary>
        internal void Watch() => _ = task.ContinueWith(
            static ended => Dispatcher.UIThread.Post(static error => ExceptionDispatchInfo.Throw((Exception)error!), ended.Exception!.InnerException),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }
}
