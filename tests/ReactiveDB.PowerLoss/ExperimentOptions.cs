// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PowerLoss;

/// <summary>Settings for one machine-interruption experiment.</summary>
/// <param name="Qemu">QEMU system emulator path.</param>
/// <param name="BaseImage">Fedora Cloud qcow2 base image, never written.</param>
/// <param name="Guest">Native AOT linux-x64 guest workload.</param>
/// <param name="Work">New output directory.</param>
/// <param name="FileSystem">ext4 or xfs.</param>
/// <param name="Commits">Row commits in the workload.</param>
/// <param name="Every">Commits between checkpoints.</param>
/// <param name="Seed">Seed for the power-cut point and crash subsets.</param>
/// <param name="RandomCut">Whether to cut power after a seeded acknowledgement count instead of after completion.</param>
/// <param name="DuringWrite">Cut before replying to the first write after the seeded ACK.</param>
/// <param name="Subsets">Random in-flight subsets per flush window.</param>
/// <param name="Profile">Workload name, or empty for ordinary files.</param>
internal sealed record ExperimentOptions(
    string Qemu,
    string BaseImage,
    string Guest,
    string Work,
    string FileSystem,
    int Commits,
    int Every,
    int Seed,
    bool RandomCut,
    bool DuringWrite,
    int Subsets,
    string Profile);
