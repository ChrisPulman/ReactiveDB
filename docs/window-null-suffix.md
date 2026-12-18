# Window null modifiers

Value window functions accept whitespace-delimited IGNORE NULLS and RESPECT NULLS suffixes, ignoring case. IGNORE NULLS skips missing values; RESPECT NULLS retains them. Literal contents remain values. Suffix recognition scans spans from the end without regex execution or match allocation.
