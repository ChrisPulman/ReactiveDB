# Pull request verification

[Verify ReactiveDB](../.github/workflows/verify.yml) runs the script fixtures, a Release solution build with warnings as errors and both documented-example compilations in one Ubuntu job before the platform matrix. The full build catches compile errors in projects outside the library. The example verifier packs both targets of all local packages with `--no-build`. Server integration and [performance](end-to-end-benchmarks.md#ci-performance-gate) remain independent.

## Required checks

GitHub [reports a conditionally skipped job as successful and recommends always() with needs](https://docs.github.com/en/pull-requests/how-tos/merge-and-close-pull-requests/troubleshooting-required-status-checks#handling-skipped-but-required-checks). [Branch protection accepts successful, skipped or neutral checks](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches/about-protected-branches#require-status-checks-before-merging).

The existing `verify` job keeps its name, both matrix keys in order, the six OS labels, both target frameworks and `fail-fast: false`. Each of the 12 required checks depends on `quick`. The job condition uses `always()` and is true on every PR regardless of the prerequisite result. Its first step exits 1 on a PR unless that result is exactly `success`. A failed, cancelled or missing preflight therefore cannot produce 12 successful skips. Later steps use the default success guard. No new required check or repository setting is needed. Manual performance dispatch retains its matrix skip. Release verification keeps its existing checks against the selected source SHA.

On Intel macOS, the build uses at most two MSBuild nodes, disables parallel project references and sets a two-processor budget for .NET during Build. Node reuse and shared compilation are disabled for the lane. The complete solution remains necessary for the analyzer asset check and both-target package inputs. The full test, coverage, Native AOT, example and recovery checks remain in place. CPU or memory starvation is a hypothesis to validate on hosted runners.

## Failure handling

SDK setup has one fallback attempt. NuGet downloads use bounded network retries. Release metadata downloads and tool restore have one fallback, and package downloads retain bounded curl retries. Tests, comparisons and uploads run once. Script cleanup retries I/O or access failures after child processes exit, waiting 500 ms up to 20 times. A persistent deletion error propagates.

[Runner recovery](../.github/workflows/rerun-lost-runner.yml) runs from the default branch on completion. It reads only GitHub metadata and never checks out, downloads artifacts from or executes the PR. The job grants only checks read and actions write. It verifies the workflow ID, repository, run, attempt, check suite and annotations. Every failure must match the hosted runner communication error exactly, with no steps or an interrupted step and no failed step. Mixed failures stay red. This intentionally leaves ambiguous failures for inspection. An interrupted quick job that also produces failed prerequisite guards is a mixed failure.

The workflow revalidates attempt one immediately before [requesting a rerun of failed jobs](https://docs.github.com/en/rest/actions/workflow-runs#re-run-failed-jobs-from-a-workflow-run). The API can also rerun dependent jobs. Only leaf failures qualify in this graph. GitHub provides no atomic attempt precondition, so avoid starting a manual rerun during recovery. A second-attempt completion cannot trigger another automatic request.

After deployment, check an intentionally broken example on a PR for 12 red checks before checkout, and inspect actual Intel job duration, memory pressure, and loss frequency. Check that a genuine runner loss alone produces one recovery and a normal test failure produces none.
