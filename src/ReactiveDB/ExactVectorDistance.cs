// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Distance arithmetic for validated exact search vectors.</summary>
internal static class ExactVectorDistance
{
    /// <summary>Validates owned and query vectors.</summary>
    /// <param name="vector">Vector to validate.</param>
    /// <param name="dimension">Required vector dimension.</param>
    /// <exception cref="ArgumentException">Invalid vector or arguments.</exception>
    /// <exception cref="ArgumentNullException">Null argument.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid bound or metric.</exception>
    internal static void Validate(float[] vector, int dimension)
    {
        ArgumentNullException.ThrowIfNull(vector);
        if (vector.Length != dimension)
        {
            throw new ArgumentException("Vector dimension mismatch.", nameof(vector));
        }

        foreach (var component in vector)
        {
            if (!float.IsFinite(component))
            {
                throw new ArgumentException("Vector components must be finite.", nameof(vector));
            }
        }
    }

    /// <summary>Computes distances using double accumulation for finite single precision inputs.</summary>
    /// <param name="left">Query.</param>
    /// <param name="right">Candidate.</param>
    /// <param name="metric">Metric.</param>
    /// <returns>Distance.</returns>
    /// <exception cref="ArgumentException">Invalid vector or arguments.</exception>
    /// <exception cref="ArgumentNullException">Null argument.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid bound or metric.</exception>
    internal static double Measure(float[] left, float[] right, VectorSearchMetric metric)
    {
        double squared = 0;
        double dot = 0;
        double normLeft = 0;
        double normRight = 0;
        for (var index = 0; index < left.Length; index++)
        {
            var a = (double)left[index];
            var b = (double)right[index];
            var delta = a - b;
            squared += delta * delta;
            dot += a * b;
            normLeft += a * a;
            normRight += b * b;
        }

        if (metric == VectorSearchMetric.Euclidean)
        {
            return Math.Sqrt(squared);
        }

        if (metric == VectorSearchMetric.InnerProduct)
        {
            return -dot;
        }

        if (normLeft == 0 || normRight == 0)
        {
            throw new ArgumentException("Cosine distance requires nonzero vectors.");
        }

        return 1 - Math.Clamp(dot / (Math.Sqrt(normLeft) * Math.Sqrt(normRight)), -1, 1);
    }
}
