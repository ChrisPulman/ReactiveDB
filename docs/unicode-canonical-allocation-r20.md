# Canonical normalization allocation improvements (R20)

Normalization preallocates its scalar buffer from the UTF-16 input length and compacts composition into that same buffer. Canonically ordered combining runs bypass the temporary sorting array. Unordered runs retain stable sorting by combining class and original position, bounding adversarial ordering to O(n log n).

The net11 Release in-process allocation check warmed each input 100 times and measured 1,000 calls with `GC.GetAllocatedBytesForCurrentThread`. Inputs match `UnicodeCanonicalBenchmarks` and include supplementary text. Ordinary input allocation decreased from 1,360 to 312 bytes per call; the 2,048-mark adversarial combining input decreased from 74,392 to 32,960 bytes per call. These figures measure allocations, not elapsed-time benchmark results.

The standalone `docs/unicode-canonical/Verify.cs` runner passed all 20,034 Unicode 17 normalization corpus rows (200,340 comparisons) on net10 and net11 with globalization invariant mode both enabled and disabled. Stable equal-class ordering is also covered by an unordered run containing equal-class marks in the TUnit regression suite.

Algorithm requirements: [Unicode normalization process](https://www.unicode.org/reports/tr15/#Description_Norm).
