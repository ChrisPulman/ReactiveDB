# BM25 allocation and ranking measurements

R20 sizes contiguous-position conversion buffers from token counts and sizes phrase bookkeeping from query counts. This avoids backing-array growth without changing posting sets, positional gaps, duplicate key checks, source ownership, cancellation checks or score arithmetic.

Ranking uses a priority queue with descending score and ascending source-order ordinal priorities. Enqueue and drain loops check cancellation. Ranking requires O(m log m) time and O(m) scratch space for m matches, including adversarial ascending scores. Equal scores retain source order.

The existing materialized benchmark harness was run on net10.0 Release with BenchmarkDotNet Dry in-process and MemoryDiagnoser. The supplied 10,000-document build baseline was 79.85 MB; the candidate measured 71,458.35 KB (69.78 MiB), about 12.6% less when interpreting the baseline MB as binary units. These are allocation observations, not statistically established throughput results. The synthetic articles contain 64 tokens drawn from eight terms.

The capacity-only intermediate measured 1,830.53 KB for multiword search and 1,173.13 KB for phrase search at 10,000 documents. Final bounded-complexity ranking measured 2,144.41 KB and 1,487.01 KB respectively. Thus the ranking change adds approximately 314 KB of scratch allocation at this size; overall search allocation reduction is not claimed. Avoiding quadratic ranking takes precedence over that additional temporary storage.

The separate ascending-score benchmark creates 10,000 fixed-length documents in increasing term-frequency order and materializes ranked results. Its Dry observation was 47.38 ms and 1.45 MB. Repeat with a sustained benchmark job on an idle machine before drawing timing conclusions.

Validation: strict Release solution build, 4,684 passing TUnit tests on each of net10.0 and net11.0, and exact 100% library line and branch coverage verified with the MTP coverage MCP server. Existing positional, cancellation, malformed argument, duplicate key and ownership cases remain covered; the ascending-score regression checks final order explicitly.
