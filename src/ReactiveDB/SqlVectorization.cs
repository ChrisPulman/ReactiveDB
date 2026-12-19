// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Flow-local choice of how SQL binding lowers queries, so differential tests can compare the paths.</summary>
/// <remarks>By default eligible queries run on the vector kernels.</remarks>
internal static class SqlVectorization
{
    /// <summary>Whether binding keeps every query on the row engine.</summary>
    private static readonly AsyncLocal<bool> RowEngine = new();

    /// <summary>Whether lowered queries use the scalar reference kernels.</summary>
    private static readonly AsyncLocal<bool> ScalarReference = new();

    /// <summary>Gets or sets a value indicating whether binding lowers eligible queries.</summary>
    internal static bool Enabled
    {
        get => !RowEngine.Value;
        set => RowEngine.Value = !value;
    }

    /// <summary>Gets or sets the kernel implementation of lowered queries.</summary>
    internal static VectorExecution Mode
    {
        get => ScalarReference.Value ? VectorExecution.Scalar : VectorExecution.Vector;
        set => ScalarReference.Value = value == VectorExecution.Scalar;
    }
}
