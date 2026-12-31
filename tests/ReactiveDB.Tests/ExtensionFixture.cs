// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates small described extensions for tests.</summary>
internal static class ExtensionFixture
{
    /// <summary>Version of every test extension.</summary>
    internal const string Version = "1.2.3";

    /// <summary>Text that must never reach an error or a catalog.</summary>
    internal const string Secret = "hunter2";

    /// <summary>Creates an extension with one scalar function that returns a constant.</summary>
    /// <param name="name">Extension identity.</param>
    /// <param name="activated">Optional callback during activation.</param>
    /// <returns>Description without optional metadata.</returns>
    internal static ApplicationExtension Constant(string name, Action<ExtensionActivationContext>? activated = null) =>
        new(name, Version, [$"app_{name}"], (context, _) =>
        {
            activated?.Invoke(context);
            return ValueTask.FromResult(Services(name));
        });

    /// <summary>Creates the services of <see cref="Constant"/>.</summary>
    /// <param name="name">Extension identity.</param>
    /// <returns>One scalar function.</returns>
    internal static ApplicationExtensionServices Services(string name) => new() { Scalars = [Scalar($"app_{name}")] };

    /// <summary>Creates a scalar function without arguments.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Function that returns one.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ApplicationScalarFunction Scalar(string name) =>
        ApplicationScalarFunction.Create(name, [], typeof(int), static (_, _) => 1);

    /// <summary>Creates a policy without limits.</summary>
    /// <param name="capabilities">Granted capabilities.</param>
    /// <returns>Host policy.</returns>
    internal static ExtensionHostPolicy Policy(params string[] capabilities) => new(capabilities, new Dictionary<string, string>(), long.MaxValue, int.MaxValue);

    /// <summary>Runs a query and joins the values of each row.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Rows separated by semicolons and values separated by commas.</returns>
    internal static async Task<string> TextAsync(DatabaseSnapshot snapshot, string sql)
    {
        var rows = new List<string>();
        await foreach (var row in snapshot.QuerySql(sql, CancellationToken.None))
        {
            var values = new List<string?>();
            foreach (var value in row.Values)
            {
                values.Add(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
            }

            rows.Add(string.Join(',', values));
        }

        return string.Join(';', rows);
    }
}
