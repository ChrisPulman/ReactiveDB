// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Stored;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Remembers the values entered for parameters until the application closes.</summary>
internal sealed class ParameterMemory
{
    /// <summary>Values by source and parameter.</summary>
    private readonly Dictionary<(string Location, string Label), ParameterInput> _inputs = [];

    /// <summary>Returns the last input for a parameter.</summary>
    /// <param name="session">Source.</param>
    /// <param name="label">Parameter as it is written.</param>
    /// <returns>The input, which is empty the first time.</returns>
    internal ParameterInput this[IDataSession session, string label] => _inputs.GetValueOrDefault((session.Location, label)) ?? new(string.Empty, ParameterType.Automatic);

    /// <summary>Remembers an input.</summary>
    /// <param name="session">Source.</param>
    /// <param name="label">Parameter as it is written.</param>
    /// <param name="input">Input.</param>
    internal void Remember(IDataSession session, string label, ParameterInput input) => _inputs[(session.Location, label)] = input;

    /// <summary>Offers a stored value until the user enters another one.</summary>
    /// <param name="session">Source.</param>
    /// <param name="parameter">Stored parameter.</param>
    internal void Suggest(IDataSession session, SavedParameter parameter)
    {
        var type = Enum.TryParse<ParameterType>(parameter.Type, out var known) ? known : ParameterType.Automatic;
        _ = _inputs.TryAdd((session.Location, parameter.Label), new(parameter.Text, type));
    }
}
