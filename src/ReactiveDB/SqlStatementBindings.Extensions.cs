// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Captures functions of described extensions and functions that the host disabled.</summary>
internal sealed partial class SqlStatementBindings
{
    /// <summary>Shared value of databases that disable nothing.</summary>
    private static readonly ImmutableDictionary<string, string> NoRestrictions = ImmutableDictionary.Create<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the action that releases the owning extension, or null when it holds no resource.</summary>
    internal Func<ValueTask>? Release { get; private init; }

    /// <summary>Gets all application scalar functions.</summary>
    internal ImmutableDictionary<string, BoundScalarFunction> Scalars => _functions;

    /// <summary>Gets the disabled functions and the experimental capability that each one needs.</summary>
    private ImmutableDictionary<string, string> Restricted { get; init; } = NoRestrictions;

    /// <summary>Gets a value indicating whether calls in the application namespace need these services.</summary>
    private bool HasApplication => !_functions.IsEmpty || !Tables.IsEmpty || !Aggregates.IsEmpty || !Restricted.IsEmpty;

    /// <summary>Creates the services of one described extension.</summary>
    /// <param name="scalars">Scalar functions.</param>
    /// <param name="tables">Table functions.</param>
    /// <param name="aggregates">Aggregate functions.</param>
    /// <param name="release">Releases the extension.</param>
    /// <returns>Services for publication.</returns>
    internal static SqlStatementBindings ForExtension(
        ImmutableDictionary<string, BoundScalarFunction> scalars,
        ImmutableDictionary<string, ApplicationTableFunction> tables,
        ImmutableDictionary<string, ApplicationAggregateFunction> aggregates,
        Func<ValueTask> release) =>
        new(false, scalars) { Tables = tables, Aggregates = aggregates, Release = release };

    /// <summary>Creates bindings that refuse the functions of disabled features.</summary>
    /// <param name="restricted">Function names and their experimental capabilities.</param>
    /// <returns>Baseline bindings.</returns>
    internal static SqlStatementBindings ForRestricted(ImmutableDictionary<string, string> restricted) =>
        new(false, ImmutableDictionary.Create<string, BoundScalarFunction>(StringComparer.OrdinalIgnoreCase)) { Restricted = restricted };

    /// <summary>Creates the failure for a disabled feature.</summary>
    /// <param name="capability">Experimental capability.</param>
    /// <param name="phase">Stage of the failure.</param>
    /// <returns>Failure that names the capability and the deployment change.</returns>
    internal static ExtensionException Disabled(string capability, ExtensionPhase phase) =>
        new(
            ExtensionErrorCode.ExperimentalDisabled,
            null,
            phase,
            $"The host disabled the experimental capability '{capability}'. Set ExtensionHostPolicy.AllowExperimental to true when the application creates the database.");

    /// <summary>Refuses calls to disabled functions outside quoted SQL text.</summary>
    /// <param name="sql">Statement text.</param>
    /// <exception cref="ExtensionException">The statement calls a disabled function.</exception>
    private void RequireEnabled(string sql)
    {
        if (Restricted.IsEmpty)
        {
            return;
        }

        for (var match = Calls.Match(sql); match.Success; match = match.NextMatch())
        {
            if (Restricted.TryGetValue(match.Groups["function"].Value, out var capability))
            {
                throw Disabled(capability, ExtensionPhase.Binding);
            }
        }
    }
}
