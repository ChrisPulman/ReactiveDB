// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.State;

/// <summary>Knows for each piece of work whether the user has continued with something else since the last step that belongs to it.</summary>
/// <remarks>
/// A key or a click begins a course of events. Everything that its handlers start belongs to it, also after a wait and on other threads. An answer in a dialog continues it.
/// </remarks>
internal sealed class UserSteps
{
    /// <summary>Moment of work that nobody asked for. It is before every step.</summary>
    private const long Never = -1;

    /// <summary>Moment of the last step of the present course of events, or null for work that no key or click started. All waiting work of this course shares it. It holds only a number.</summary>
    private readonly AsyncLocal<StrongBox<long>?> _course = new();

    /// <summary>Moment of the latest key or click.</summary>
    private long _latest;

    /// <summary>Gets the present moment. Each key, each click and each dialog is a new one.</summary>
    internal long Now { get; private set; }

    /// <summary>Gets the identity of the present course of events, or null outside one.</summary>
    internal object? Course => _course.Value;

    /// <summary>Gets a value indicating whether the user has continued with something else, so that the present work must not take the keyboard or change what is visible.</summary>
    internal bool IsLate => IsBefore(_latest);

    /// <summary>Notices a key or a click.</summary>
    internal void Count() => _latest = Next();

    /// <summary>Begins a new moment, such as the one in which a dialog appears.</summary>
    /// <returns>The moment.</returns>
    internal long Next() => ++Now;

    /// <summary>Begins a course of events for the handlers of a key or a click.</summary>
    internal void Enter() => _course.Value = new(Now);

    /// <summary>Ends the part of a course of events in which its handlers run. What they have started still belongs to it.</summary>
    internal void Leave() => _course.Value = null;

    /// <summary>Begins a course of events for a command, unless it is a part of one. An asynchronous method calls this first, so that its caller is not changed.</summary>
    internal void Begin() => _course.Value ??= new(Now);

    /// <summary>Marks the present work as one that nobody asked for, such as a check that runs again and again. An asynchronous method calls this first, so that its caller is not changed.</summary>
    internal void BeginAlone() => _course.Value = new(Never);

    /// <summary>Notices a step of the user that belongs to the present course of events, such as the answer in a dialog.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Continue() => _course.Value?.Value = Now;

    /// <summary>Notices that the user has asked again for work that still runs, such as with another click on its button. The user waits for it, so it is not late.</summary>
    /// <param name="course">Course of events of the running work, as <see cref="Course"/> named it when the work began.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Continue(object? course) => (course as StrongBox<long>)?.Value = Now;

    /// <summary>Reports whether the last step of the present course of events was before a moment.</summary>
    /// <param name="moment">Moment.</param>
    /// <returns>Whether it was. Work that does not belong to a course is never too late.</returns>
    internal bool IsBefore(long moment) => _course.Value is { } course && course.Value < moment;

    /// <summary>Reports whether the user has pressed a key or clicked after a moment.</summary>
    /// <param name="moment">Moment.</param>
    /// <returns>Whether something was pressed.</returns>
    internal bool IsAfter(long moment) => _latest > moment;
}
