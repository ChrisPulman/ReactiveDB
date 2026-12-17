# Equal width histogram bins

`equi_width_bins(min, max, count[, nice])` returns upper boundaries of equal width numeric bins. Enable `nice` to round the step to a decimal multiple of 1, 2, or 5 and expand bounds. Null arguments return null; invalid bounds and nonpositive counts raise a format error.

For example, `equi_width_bins(0.1, 2.7, 4, true)` yields `[0.5, 1, 1.5, 2, 2.5, 3]`.
