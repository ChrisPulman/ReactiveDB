# Raw nested column chunks

The internal ReadNestedChunkAsync loader validates exact physical path components and reads the dictionary/data region into a bounded buffer. Repeated value counts are independent of logical rows. Returned schema metadata supports later logical conversion; page decoding is separate.
