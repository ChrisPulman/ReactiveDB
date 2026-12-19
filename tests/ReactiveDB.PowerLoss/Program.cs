// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.PowerLoss;

// R07 machine-interruption harness. Runs on a Linux host with QEMU/KVM; never touches host disks other than files in the work directory.
//   <qemu> <base.qcow2> <guest> <work> <ext4|xfs> <commits> <every> <seed> <done|random> <subsets>
const int ArgumentCount = 10;

const int Failed = 1;

const int UsageError = 2;

if (args.Length != ArgumentCount)
{
    await Console.Error.WriteLineAsync("Usage: <qemu> <base.qcow2> <guest> <work> <ext4|xfs> <commits> <every> <seed> <done|random> <subsets>").ConfigureAwait(false);
    return UsageError;
}

var options = new ExperimentOptions(
    args[0],
    args[1],
    args[2],
    args[3],
    args[4],
    Parse(args[5]),
    Parse(args[6]),
    Parse(args[7]),
    args[8] == "random",
    Parse(args[9]));

return await new Experiment(options).RunAsync(CancellationToken.None).ConfigureAwait(false) ? 0 : Failed;

// Parses a non-negative count.
static int Parse(string value) => int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
