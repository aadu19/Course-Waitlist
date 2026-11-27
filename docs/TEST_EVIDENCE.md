# Course Enrollment Test Evidence

## 1. Environment

- **OS:** Windows.
- **Target framework:** `net10.0`.
- **SDK used:** .NET SDK `10.0.404`, verified by running `& "$env:TEMP\dotnet-sdk10-next\dotnet.exe" --version`.
- **SDK location:** Temporary SDK at `%TEMP%\dotnet-sdk10-next`; a system-wide .NET SDK was unavailable.
- The final recorded test run was performed after the review-feedback code changes and before adding this documentation-only file.

## 2. Test framework and dependencies

The test project uses xUnit `2.9.3`, `xunit.runner.visualstudio` `3.1.4`, and `Microsoft.NET.Test.Sdk` `17.14.1`. HTTP integration tests use `Microsoft.AspNetCore.Mvc.Testing` `10.0.4`. Persistence tests use SQLite through the API project's EF Core SQLite dependency, `Microsoft.EntityFrameworkCore.Sqlite` `10.0.4`; `SQLitePCLRaw.bundle_e_sqlite3` is `2.1.13`. `coverlet.collector` `6.0.4` is referenced, but no coverage report was generated.

Service tests use separate temporary SQLite files. API tests use a shared in-memory SQLite database per test factory.

## 3. Commands and recorded outcomes

The test command used for the suite was:

```powershell
& "$env:TEMP\dotnet-sdk10-next\dotnet.exe" test "D:\AIRepo\CharlesSchwabAI\tests\CharlesSchwabAI.Tests\CharlesSchwabAI.Tests.csproj" --no-restore
```

| Stage | Actual outcome |
|---|---|
| After concurrency-focused test additions | 19 passed, 0 failed, 0 skipped |
| After acceptance-criteria test additions | 22 passed, 0 failed, 0 skipped |
| Final run after selected review feedback | 27 passed, 0 failed, 0 skipped; duration 8 seconds |

The final run discovered 27 test cases in one test assembly. Earlier attempts during test editing included compile errors and one assertion failure (26 passed, 1 failed): the test compared a lower-case course code even though the service normalizes codes to uppercase. The test data was corrected; the final run passed.

The concurrency-focused tests were also run using this PowerShell loop:

```powershell
$dotnet = "$env:TEMP\dotnet-sdk10-next\dotnet.exe"; for ($run = 1; $run -le 5; $run++) { Write-Output "Concurrency test pass $run"; & $dotnet test "D:\AIRepo\CharlesSchwabAI\tests\CharlesSchwabAI.Tests\CharlesSchwabAI.Tests.csproj" --no-build --no-restore --filter "FullyQualifiedName~Concurrent"; if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE } }
```

At that stage, six enrollment/drop concurrency tests passed in each of five consecutive runs. Three concurrent catalog-duplicate tests were added afterward; they passed in the final 27-test suite, but were not included in that five-run filtered repetition.

Formatting was checked with:

```powershell
& "$env:TEMP\dotnet-sdk10-next\dotnet.exe" format "D:\AIRepo\CharlesSchwabAI\CharlesSchwabAI.sln" --verify-no-changes --no-restore
```

Result: exited successfully with no formatting changes reported.

## 4. Acceptance-criteria traceability

All tests below were included in the final 27-test run unless marked otherwise.

| # | Acceptance criterion | Test evidence |
|---:|---|---|
| 1 | Eligible learner enrolls when capacity is available | `EnrollsWithinCapacityAndPromotesWaitlistInFifoOrder` |
| 2 | Eligible learner joins the waitlist when full | `EnrollsWithinCapacityAndPromotesWaitlistInFifoOrder` |
| 3 | Duplicate enrollment creates no duplicate | `RejectsDuplicateActiveRegistration`; `ConcurrentDuplicateEnrollmentCreatesOnlyOneRegistration` |
| 4 | Duplicate waitlist request creates no duplicate | `RejectsDuplicateWaitlistEntry` |
| 5 | Prerequisite failure prevents enrollment | `RejectsMissingPrerequisitesAndAllowsEnrollmentAfterCompletion`; `UnmetPrerequisitesReturnUnprocessableEntity` |
| 6 | Prerequisite failure prevents waitlisting | `RejectsLearnerWithoutPrerequisitesFromWaitlist` |
| 7 | Enrolled learner can drop | `DroppingWithoutWaitlistLeavesTheSeatAvailable`; `RepeatedDropReturnsNotFoundWithoutPromotingAgain` |
| 8 | Drop promotes earliest eligible waiter | `EnrollsWithinCapacityAndPromotesWaitlistInFifoOrder`; `SkipsWaitlistedLearnersWhoAreNoLongerEligible` |
| 9 | Drop without waiters leaves a seat available | `DroppingWithoutWaitlistLeavesTheSeatAvailable` |
| 10 | Repeated drop has a clear result | `RepeatedDropReturnsNotFoundWithoutPromotingAgain`; `DuplicateEnrollmentAndRepeatedDropMapToExpectedStatuses` |
| 11 | Invalid learner drop has a clear result | `DroppingUnknownLearnerReturnsNotFoundWithoutChangingState` |
| 12 | FIFO ordering is preserved | `EnrollsWithinCapacityAndPromotesWaitlistInFifoOrder`; `ConcurrentWaitlistJoinsReceiveUniquePositionsInPersistedFifoOrder` |
| 13 | Ineligible front waiter is skipped and retained | `SkipsWaitlistedLearnersWhoAreNoLongerEligible` |
| 14 | Next eligible waiter is promoted | `SkipsWaitlistedLearnersWhoAreNoLongerEligible` |
| 15 | Remaining waitlist order is preserved | `SkipsWaitlistedLearnersWhoAreNoLongerEligible` |
| 16 | Learner is not both enrolled and waitlisted | `DatabaseRejectsDuplicateOfferingLearnerRegistration` checks the unique constraint; enrollment/promotion tests also assert resulting registration state. |
| 17 | Concurrent enrollment does not exceed capacity | `ConcurrentEnrollmentsNeverExceedOfferingCapacity` |
| 18 | Concurrent same-learner requests do not create duplicates | `ConcurrentDuplicateEnrollmentCreatesOnlyOneRegistration` |
| 19 | Concurrent drop/promotion and enrollment/drop preserve consistency | `ConcurrentDropsPromoteAtMostOneWaitlistedLearner`; `ConcurrentDropsForDifferentLearnersPromoteAWaitlistedLearnerOnlyOnce`; `ConcurrentEnrollmentAndDropPreserveFifoPromotionAndCapacity` |

Additional verified cases include positive capacity validation and the database check (`InvalidCapacityReturnsBadRequest`, `DatabaseRejectsNonPositiveOfferingCapacity`), capacity above 10,000 (`PositiveCapacityAboveTenThousandIsAccepted`), atomic rollback after failed promotion (`FailedPromotionRollsBackTheDrop`), and SQLite lock contention mapping (`SqliteWriterContentionReturnsServiceUnavailable`).

## 5. Important edge cases exercised

- Missing prerequisites block both enrollment and waitlisting; a learner can enroll after a completion is recorded.
- A waitlisted learner whose prerequisite completion is removed is skipped but remains queued; the following eligible learner is promoted and later entries retain order.
- Duplicate enrollment, duplicate waitlisting, repeated drop, and dropping an unknown learner return explicit conflict/not-found results and leave expected registration state.
- Database constraints reject zero capacity and a second registration for the same offering/learner, even with a different status.
- A database trigger simulates promotion failure; `FailedPromotionRollsBackTheDrop` verifies the original enrollment and waitlist state remain.
- Concurrency tests synchronize starts with `TaskCompletionSource`; the SQLite lock-response integration test holds a writer transaction rather than relying on arbitrary sleeps.

## 6. Defects discovered and fixed

- Review found an undocumented API maximum of 10,000 seats despite the positive-capacity requirement. Validation now permits positive `int` capacities; the API boundary is tested at 10,001.
- Review found concurrent catalog duplicate checks could lose a race to database uniqueness constraints and return an unhandled database error. Course, prerequisite, and completion writes now map SQLite unique/primary-key violations to their corresponding `409` domain errors. Concurrent tests verify one successful insert, one conflict, and one persisted row for each.
- Review found SQLite `BUSY`/`LOCKED` exceptions could surface as HTTP 500. The middleware now logs these lock conflicts and returns `503` with `Retry-After: 1`; an API test holds a writer lock to verify this.
- One interim test assertion used the caller's lower-case course code instead of the normalized stored value. The test was corrected; this was a test expectation issue, not a product defect.

## 7. Remaining gaps and follow-up risks

- The repeated concurrency run covers six enrollment/drop scenarios, not a sustained load test. Catalog duplicate races passed once in the final suite but were not independently stress-repeated.
- No multi-process, multi-node, network-filesystem, throughput, or long-duration load test was run. SQLite remains a single-writer database; this evidence does not establish production-scale throughput.
- The lock test verifies the API's contention response with a short timeout in the test factory; it does not wait for or simulate the production 30-second timeout.
- No automated migration/upgrade test exists; the application currently uses `EnsureCreatedAsync`.
- Prerequisite cycles are not rejected or tested. Course completion provenance is trusted and not validated by these tests.
- No code-coverage report was produced. A passing test suite is not proof of exhaustive behavior or coverage.
- Criterion 16 is verified through the unique database constraint and post-operation state assertions; there is no separate API test that attempts to create both statuses in one learner/offering through the service.
