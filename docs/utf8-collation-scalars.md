# UTF8 collation comparison and hashing

Text keys are compared by Unicode scalar value. This gives the same ordering as lexicographic UTF8 bytes, including supplementary characters that sort after the basic multilingual plane. Ordinary ASCII and other non-surrogate characters are read directly, without encoding buffers.

Binary and case-only policies replace each unpaired UTF16 surrogate with U+FFFD, matching the existing encoding fallback. Normalization policies continue to reject malformed UTF16 before producing their keys. Hashing encodes the same scalar sequence in bounded stack buffers, keeping surrogate pairs together at buffer boundaries, so text that compares equal has the same hash, including malformed text and its replacement-character equivalent. Hash values remain process-local implementation details.

Case folding and normalization still produce the shared transformed key before comparison or hashing. These transformations can allocate strings; comparison and hashing no longer allocate byte arrays.

The memory-diagnosed SqlCollationScalarBenchmarks fixture includes the previous encoded comparison and hash as baselines alongside the optimized implementations, with ASCII, supplementary and malformed text workloads. Run through the repository benchmark harness on the target machine to collect before/after timings and allocation measurements.
