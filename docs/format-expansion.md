# FORMAT grouping and dynamic specifications

FORMAT accepts integer grouping with a literal separator, for example FORMAT('{:t_}', -1234567) produces -1_234_567. Nested argument fields supply nonnegative widths and precisions: FORMAT('{0:{1}.{2}f}', 1.234, 6, 2) produces two spaces followed by 1.23. Automatic and explicit argument indexing must remain consistent. Null arguments propagate null.
