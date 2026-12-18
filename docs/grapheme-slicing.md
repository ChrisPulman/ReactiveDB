# Grapheme slicing

left_grapheme(text, count), right_grapheme(text, count), substring_grapheme(text, start[, length]) and substr_grapheme count extended grapheme clusters. Combining marks, joined emoji, skin tones and flag pairs stay together. Segmentation walks spans without allocating an array of boundaries or a substring per cluster.

Starts are one-based; negative starts count from the end. A zero start precedes the first cluster, reducing a positive length by one. Negative lengths select clusters before the start. Negative edge counts omit clusters from the opposite end. Ranges clip to the input bounds; signed 64-bit coordinates cannot overflow intermediate range arithmetic. Omitted length extends by 4294967295 clusters. Any null argument returns null; invalid arities and nonnumeric coordinates fail.

For example, substring_grapheme('é👩‍💻🇬🇧x', 2, 2) returns '👩‍💻🇬🇧'.
