# Text similarity

jaro_similarity(a,b [, score_cutoff]) computes the Jaro score. jaro_winkler_similarity adds a bonus for a shared prefix of up to four characters when the Jaro score exceeds 0.7. Scores below the cutoff return zero. The default cutoff is zero.

jaccard(a,b) compares distinct character sets using intersection over union. Empty input raises FormatException.

Comparisons are case sensitive and operate on Unicode scalar values. Null operands, including an explicit null cutoff, return null.
