# Exact vector search

The internal ExactVectorIndex<TKey> snapshots finite single-precision vectors and unique keys. Search accepts a positive k, a key predicate and an explicit cancellation token. It scans accepted vectors with O(k) candidate memory. Results use ascending Euclidean distance, cosine distance (1 minus normalized dot product), or negative inner product, with insertion order breaking exact ties. Cosine rejects zero norms. Dimensions must be positive and match at construction and query time. Keys must be immutable with stable equality.
