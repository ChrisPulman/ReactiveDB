// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Determines the schema, estimate and reader of one table function call.</summary>
/// <param name="arguments">Literal argument values, including nulls.</param>
/// <param name="cancellationToken">Cancels binding.</param>
/// <returns>Schema and reader that stay unchanged for the statement.</returns>
/// <remarks>
/// Throw <see cref="FormatException"/> to reject arguments. Its message is shown to the SQL caller, so it must not contain secrets.
/// The messages of all other exceptions are removed. The engine can bind a statement more than once, so a binder must not have side effects.
/// </remarks>
public delegate ApplicationTableBinding ApplicationTableBinder(IReadOnlyList<object?> arguments, CancellationToken cancellationToken);
