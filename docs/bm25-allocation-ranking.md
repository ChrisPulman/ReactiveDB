# BM25 allocation and ranking measurements

The index sizes token conversion buffers from document lengths and phrase bookkeeping from the number of phrases. It preserves source ownership, token positions and score arithmetic.

The ranker scans for the first out-of-order score. Already ordered results need no scratch buffer. For unordered scores, it uses a stable merge sort and rents space for at most half the result count, rounded up by the array pool. Equal scores take the left entry first to retain document insertion order. The merge skips already ordered runs and checks cancellation as it processes hits. A finally block returns the buffer and clears references even if the search is cancelled.

For m matches, ranking takes O(m) time on ordered input and O(m log m) time in the worst case. Its maximum auxiliary space is O(m).

## Benchmark method

Use the Release BenchmarkDotNet posting index workload with 10,000 synthetic articles of 64 tokens drawn from eight terms. Compare the same run settings on each revision. The separate ascending-score benchmark supplies 10,000 fixed-length articles in increasing term-frequency order.

The .NET 11 measurements below use in-process execution, two warmups and six 150 ms measurement iterations with MemoryDiagnoser. Other builds were running concurrently, so elapsed times have substantial uncertainty.

| Implementation | Build | Multiword | Conjunctive | Phrase |
| --- | ---: | ---: | ---: | ---: |
| Original insertion sort | 81,774.66 KB | 1,827.78 KB | 1,827.78 KB | 1,171.02 KB |
| Presized buffers and priority queue | 71,470.52 KB | 2,140.41 KB | 2,140.41 KB | 1,482.91 KB |
| Presized buffers and pooled merge sort | 71,471.50 KB | 1,827.77 KB | 1,827.77 KB | 1,174.04 KB |

Presizing the buffers saved about 12.6% of build allocations. The priority queue reduced worst-case ranking time complexity but added about 313 KB per multiword search. This result motivated the pooled merge implementation.

The pooled merge retained the build savings and removed the extra multiword allocation. Phrase search allocated about 3 KB more than the original version. Its mean elapsed time for this dataset was 6.27 ms, compared with 7.37 ms for the priority queue and 27.99 ms for insertion sort. Pool reuse depends on runtime conditions. Cold or concurrent searches can allocate additional buffers.
