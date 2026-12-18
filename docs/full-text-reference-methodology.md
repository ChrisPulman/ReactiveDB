# Full-text reference methodology

The reference suite enumerates all eight Boolean assignments for three terms, including an empty document. Six independently evaluated truth expressions cover compound conjunction, disjunction, complements, repeated clauses and repeated phrase terms.

A separate corpus enumerates all binary word sequences through length four, plus the empty sequence. A direct sliding-window scan computes singleton and two-word phrase frequencies, including overlapping repetitions. Independent arithmetic checks every score and stable ordering with default saturation and length normalization; all documents contribute to average length.

The primary acceptance fixture is TechnicalSpecification.md section 19.7: documents 1 = red fox and 2 = blue whale, original query fox, expected key 1. Token policy is version 1, invariant lowercase and accent stripping, with no stopwords. EXT-09 also requires persistence, analyzer identity and rebuild behavior; those remain outside these immutable component tests. A supplementary published two-document full-text article fixture checks membership with singular words and explicit normalization. Its default stemming and zero-valued example scores remain an open compatibility gap: this component uses positive smoothed base-ten inverse document frequency and has no stemming. Position-gap cases explicitly distinguish adjacent words from words separated by a removed stopword, including arbitrary intervening words. Existing validation tests cover null and invalid arguments.

These tests use managed arrays and TUnit assertions, require no external engine or reflection, and make no SQL or production changes. Existing full-text benchmarks remain the performance reference.
