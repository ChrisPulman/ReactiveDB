# Associated extrema with null keys

Use arg_min_nulls_last(value, key[, n]) or arg_max_nulls_last(value, key[, n]) to retain null payloads and place null comparison keys after every non-null key. Equal keys preserve input order; aggregate ORDER BY resolves ties explicitly. With n, the result is a list of up to n payloads. Empty input returns null. The limit must be a positive integer.
