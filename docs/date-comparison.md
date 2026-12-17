# Date comparisons

DATE values promote to midnight TIMESTAMP values for mixed comparisons. Join and grouping keys share the same normalization and hashes. A timestamp later in the day remains greater than its date.
