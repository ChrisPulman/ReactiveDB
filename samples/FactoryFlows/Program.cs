// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using FactoryFlows;

const int deadlineSeconds = 60;

var examples = new Dictionary<string, Func<CancellationToken, Task>>(StringComparer.OrdinalIgnoreCase)
{
    ["factories"] = Flows.FactoriesAsync,
    ["local"] = LocalFlow.RunAsync,
    ["lan"] = Flows.LanAsync,
    ["remote"] = Flows.RemoteAsync,
    ["config"] = Flows.ConfigAsync,
    ["reconnect"] = Flows.ReconnectAsync,
};

if (args.Length > 1 || (args.Length == 1 && !examples.ContainsKey(args[0])))
{
    await Console.Error.WriteLineAsync($"Choose one of {string.Join(", ", examples.Keys)} or omit the argument to run all six.").ConfigureAwait(false);
    return 1;
}

foreach (var (name, run) in examples)
{
    if (args.Length != 0 && !string.Equals(name, args[0], StringComparison.OrdinalIgnoreCase))
    {
        continue;
    }

    await Console.Out.WriteLineAsync($"--- {name} ---").ConfigureAwait(false);
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(deadlineSeconds));
    await run(deadline.Token).ConfigureAwait(false);
}

return 0;
