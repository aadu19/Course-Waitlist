# AI-Assisted Engineering Record

## Evidence and attribution

Quoted prompts below are verbatim excerpts from the conversation; longer prompts are excerpted, not reconstructed. AI response descriptions are concise summaries, not quotations. The listed files were checked in the workspace. Git was unavailable when this record was first assembled; the project was later initialized and pushed after the user requested it. Commit history does not establish which individual lines were AI-authored.

The user supplied the assessment requirements, business assumptions, scope constraints, approvals, and later selected the code-review feedback to address. The AI produced analysis, design and plan drafts, implementation/test edits, review comments, and documentation edits. User approval or selection is recorded as a decision, not as independent technical verification.

No engineering suggestion is explicitly recorded as rejected in the available conversation. Where an activity says “None recorded,” no rejection is inferred. Out-of-scope infrastructure was not added in accordance with the user’s constraints.

## 1. Repository analysis

- **Objective:** Inspect the existing workspace before proposing or writing implementation code.
- **Prompt used:** “Before writing any code, thoroughly inspect the entire existing repository.” The request also required no file modifications and a gap analysis.
- **AI response:** Reported that the existing application was Python/FastAPI and that it did not contain a .NET solution or enrollment domain; recommended not forcing the assessment into that application without confirming the desired target.
- **Files affected:** None. The user had explicitly prohibited edits at this stage.
- **Suggestions accepted:** The user subsequently requested a separate project for the assessment.
- **Suggestions modified:** The task changed from analysis-only to creating a new project, leaving the existing application untouched.
- **Suggestions rejected:** None recorded.
- **Independent verification:** Repository inspection; no build or tests were applicable.
- **Outcome:** Analysis did not result in source changes.

## 2. Project bootstrap and technology choice

- **Objective:** Create a standalone assessment project.
- **Prompt used:** “create a new project for this assessment.”
- **AI response:** Asked for target framework, database, scope, and project name. The user selected .NET 10, SQLite, the full feature, and `CharlesSchwabAI`.
- **Files affected:** Project scaffold and initial solution files: `CharlesSchwabAI.sln`, `README.md`, `.gitignore`; API project files under `src/CharlesSchwabAI.Api/`; and test project files under `tests/CharlesSchwabAI.Tests/`.
- **Suggestions accepted:** The standalone .NET project was created rather than modifying the original Python application.
- **Suggestions modified:** Technology and project identity were set by the user; they are user decisions, not AI recommendations.
- **Suggestions rejected:** None recorded.
- **Independent verification:** Inspected the project files. `src/CharlesSchwabAI.Api/CharlesSchwabAI.Api.csproj` targets `net10.0`; its persistence dependency is EF Core SQLite.
- **Outcome:** A separate .NET 10 API solution with SQLite persistence and xUnit tests exists in the workspace.

## 3. Architecture, business rules, and implementation plan

- **Objective:** Design a proportionate solution, then break the approved design into reviewable implementation steps and tests.
- **Prompt used:** “Based on your repository analysis, propose a minimal, maintainable design for the enrollment and waitlist feature.” The user supplied assumptions for capacity, eligibility, FIFO, duplicate handling, and atomic promotion, and requested at least two alternatives. Follow-up: “Convert the approved technical design into an implementation plan.”
- **AI response:** Proposed an EF Core/SQLite service boundary, a single active registration state per learner/offering, database uniqueness constraints, FIFO by generated registration ID, and serializable transactions for enrollment and drop/promotion. Produced an implementation plan and acceptance-criteria traceability matrix.
- **Files affected:** None during design and planning; both prompts prohibited source edits.
- **Suggestions accepted:** The user approved the implementation plan. The design stayed within the assessment scope.
- **Suggestions modified:** The design was applied to the newly created .NET project rather than the original Python application.
- **Suggestions rejected:** None explicitly recorded.
- **Independent verification:** Source and project conventions were inspected during design. No runtime tests were applicable to a proposal.
- **Outcome:** Design and plan were approved before implementation began.

## 4. Domain model and persistence implementation

- **Objective:** Represent learners, courses, prerequisites, completions, offerings, and active registration state while protecting core data constraints.
- **Prompt used:** “Implement the required domain models” and “Follow the existing starter project's architecture, naming conventions, target framework and coding standards.”
- **AI response:** Added EF Core entities and mappings for learners, courses, course prerequisites, completions, offerings, and registrations. A registration has `Enrolled` or `Waitlisted` status. The database mapping includes a positive-capacity check, registration uniqueness per offering/learner, prerequisite/completion keys, and a waitlist lookup index.
- **Files affected:** `src/CharlesSchwabAI.Api/Domain/Entities.cs`, `src/CharlesSchwabAI.Api/Data/EnrollmentDbContext.cs`, `src/CharlesSchwabAI.Api/Program.cs`, and the API project configuration.
- **Suggestions accepted:** The approved registration model and SQLite persistence approach were implemented.
- **Suggestions modified:** No separate repository abstraction was introduced; services use `EnrollmentDbContext` directly.
- **Suggestions rejected:** None recorded.
- **Independent verification:** The final test suite exercised database constraints and service behavior; see Verification V3.
- **Outcome:** The implemented model stores one active registration per learner/offering. Dropping deletes the row rather than retaining history.

## 5. Enrollment and drop implementation

- **Objective:** Implement enrollment, duplicate checks, prerequisite validation, learner drops, clear results, and atomic state updates.
- **Prompt used:** “Implement the enrollment service and its interface where appropriate,” including requirements for duplicate prevention, prerequisite failures, invalid requests, and “Maintain course capacity and waitlist consistency.”
- **AI response:** Implemented `IEnrollmentService` and `EnrollmentService`. Enrollment validates entities, active registration, and prerequisites, then selects `Enrolled` or `Waitlisted` from the current enrolled count. Drop removes the active registration and, for an enrolled learner, invokes promotion before committing.
- **Files affected:** `src/CharlesSchwabAI.Api/Services/IEnrollmentService.cs`, `src/CharlesSchwabAI.Api/Services/EnrollmentService.cs`, `src/CharlesSchwabAI.Api/Controllers/EnrollmentsController.cs`, `src/CharlesSchwabAI.Api/Services/DomainException.cs`, and `src/CharlesSchwabAI.Api/Middleware/DomainExceptionMiddleware.cs`.
- **Suggestions accepted:** The user-approved design and transaction boundary were implemented.
- **Suggestions modified:** Error outcomes use the project’s `DomainException` and HTTP middleware rather than adding an external result library or infrastructure.
- **Suggestions rejected:** None recorded.
- **Independent verification:** Service and HTTP tests exercised successful enrollment, duplicates, prerequisite failures, drop errors, and persisted state; final result is Verification V3.
- **Outcome:** The service returns `EnrollmentResult(Status, WaitlistPosition)` and `DropResult(WasWaitlisted, PromotedLearnerId)`. A failed transaction is not committed.

## 6. FIFO waitlist and promotion

- **Objective:** Insert eligible learners into a deterministic FIFO queue and promote the earliest eligible learners when seats are available.
- **Prompt used:** “Add eligible learners to a FIFO waitlist when the course is full” and “Skip ineligible waitlisted learners during promotion but retain them in the queue.”
- **AI response:** Waitlist queries order registrations by generated ID. Promotion scans in that order, skips ineligible learners without changing their rows, and promotes eligible learners until available seats are filled. Position is calculated for responses and is not stored.
- **Files affected:** Primarily `src/CharlesSchwabAI.Api/Services/EnrollmentService.cs`, `src/CharlesSchwabAI.Api/Controllers/EnrollmentsController.cs`, and `src/CharlesSchwabAI.Api/Data/EnrollmentDbContext.cs`.
- **Suggestions accepted:** FIFO by registration ID and skip-but-retain eligibility handling were implemented.
- **Suggestions modified:** Promotion is part of the existing enrollment/drop service transaction, rather than a separate worker or background service.
- **Suggestions rejected:** No background worker or external queue was introduced; none was required by the user’s scope.
- **Independent verification:** Tests assert FIFO order, promotion of the next eligible learner, retention and ordering of ineligible/remaining waiters, and capacity; see Verification V3.
- **Outcome:** Waitlist entries retain relative ID order; promotion is persisted in the operation’s transaction.

## 7. Concurrency review

- **Objective:** Review six enrollment/drop/promotion races and correct only concrete problems while preserving SQLite.
- **Prompt used:** “Review the current course enrollment implementation specifically for concurrency problems,” covering last-seat enrollment, same-learner enrollment, simultaneous drops, concurrent waitlist joins, duplicate promotion, and enrollment racing with drop/promotion.
- **AI response:** Identified stale-read risks in an unsynchronized design, then found the current service already places enrollment and drop/promotion state transitions in serializable SQLite transactions. No production service change was indicated at that stage; tests were added for previously uncovered interleavings.
- **Files affected:** `tests/CharlesSchwabAI.Tests/EnrollmentServiceTests.cs`.
- **Suggestions accepted:** The user requested corrections only if necessary; focused tests were added instead of adding an in-memory lock or distributed locking.
- **Suggestions modified:** Coverage was expanded for distinct concurrent drops, concurrent waitlist joins, and enrollment racing with promotion.
- **Suggestions rejected:** No additional lock or infrastructure was added because the persisted SQLite transaction strategy already serialized writers.
- **Independent verification:** The then-current suite reported 19 passing tests. The `FullyQualifiedName~Concurrent` filter ran six tests successfully in five consecutive runs. Later test results are recorded in V3.
- **Outcome:** At that review stage, no concurrency-specific production defect was found in enrollment/drop/promotion.

## 8. Acceptance-test generation

- **Objective:** Cover every listed enrollment, drop, waitlist, and concurrency acceptance scenario with independent xUnit tests and state assertions.
- **Prompt used:** “Create focused automated tests covering every assessment acceptance criterion,” including the 19 numbered scenarios and deterministic synchronization guidance.
- **AI response:** Audited existing tests, added missing prerequisite-on-full, no-waiter drop, invalid drop, remaining FIFO queue, and state-invariant assertions; concurrency tests use `TaskCompletionSource` gates rather than sleeps.
- **Files affected:** `tests/CharlesSchwabAI.Tests/EnrollmentServiceTests.cs` and `tests/CharlesSchwabAI.Tests/EnrollmentApiTests.cs`.
- **Suggestions accepted:** The user’s scenario list and Arrange/Act/Assert and no-sleep requirements were followed.
- **Suggestions modified:** Existing tests were extended where a focused existing case could cover the requirement; no separate mocking layer was added.
- **Suggestions rejected:** None recorded.
- **Independent verification:** At that stage, the test project reported 22 passed, 0 failed, 0 skipped. After subsequent review-feedback corrections, the final suite reported 27 passed; see V3.
- **Outcome:** Tests cover the requested assessment criteria and verify both service results and persisted state.

## 9. Independent code review

- **Objective:** Critically review the implementation without assuming passing tests established correctness.
- **Prompt used:** “Review the entire course enrollment and FIFO waitlist implementation as if it were submitted for a senior engineering assessment. Do not assume the implementation is correct simply because unit tests pass.”
- **AI response:** Added three review comments: the offering request had an undocumented 10,000 capacity ceiling; catalog duplicate pre-checks could race with unique constraints and surface as HTTP 500; SQLite busy/locked errors could also surface as HTTP 500 after the timeout.
- **Files affected:** No source files during the review itself; comments were attached to `ApiModels.cs`, `CatalogService.cs`, and `appsettings.json`.
- **Suggestions accepted:** The user selected all three review comments for action through the feedback workflow.
- **Suggestions modified:** The feedback was addressed in code and tests in the next activity.
- **Suggestions rejected:** None of the three selected comments were rejected.
- **Independent verification:** Source was reviewed directly; the findings were not inferred solely from test outcomes. No files were edited during the review.
- **Outcome:** Three actionable findings were recorded and then addressed.

## 10. Review-feedback corrections

- **Objective:** Implement only the three selected code-review corrections.
- **Prompt used:** The user invoked the feedback workflow and selected the comments about the capacity limit, duplicate catalog races, and SQLite lock errors.
- **AI response:** Changed capacity validation to accept all positive `int` values; mapped specific SQLite unique/primary-key violations for course, prerequisite, and completion creation to their `409` domain errors; mapped SQLite `BUSY`/`LOCKED` errors, including wrapped exceptions, to logged `503` responses with `Retry-After: 1`.
- **Files affected:** `src/CharlesSchwabAI.Api/Models/ApiModels.cs`, `src/CharlesSchwabAI.Api/Services/CatalogService.cs`, `src/CharlesSchwabAI.Api/Middleware/DomainExceptionMiddleware.cs`, `tests/CharlesSchwabAI.Tests/EnrollmentApiFactory.cs`, `tests/CharlesSchwabAI.Tests/EnrollmentApiTests.cs`, and `tests/CharlesSchwabAI.Tests/EnrollmentServiceTests.cs`.
- **Suggestions accepted:** All three selected comments were implemented; database constraints remain in place.
- **Suggestions modified:** Lock contention returns a retryable response rather than automatically retrying an operation.
- **Suggestions rejected:** Automatic retry was not added; the chosen correction reports bounded SQLite lock contention explicitly and avoids retrying arbitrary database errors.
- **Independent verification:** V3 tests cover capacity 10,001, concurrent duplicate course/prerequisite/completion requests, and an API request blocked by a held SQLite writer lock.
- **Outcome:** All 27 tests passed and formatting verification passed; the three feedback comments were marked resolved.

## 11. Design documentation

- **Objective:** Describe the actual implementation and its trade-offs without documenting unimplemented architecture.
- **Prompt used:** “Create docs/DESIGN.md for the implemented course enrollment and waitlist feature. Document the actual implementation, not an idealized design.”
- **AI response:** Wrote the service and persistence boundaries, entity model, workflows, FIFO and eligibility rules, invariants, SQLite behavior, error mapping, Mermaid sequence diagrams, and known limitations.
- **Files affected:** `docs/DESIGN.md`.
- **Suggestions accepted:** The documentation was based on inspected source, including the direct `DbContext` service boundary and current SQLite error behavior.
- **Suggestions modified:** The document explicitly records limitations such as no migrations, no registration history, and no prerequisite-cycle detection.
- **Suggestions rejected:** No idealized repository, distributed-lock, or background-worker design was documented as implemented.
- **Independent verification:** Source files were inspected before writing and the resulting document was reviewed against them. No tests were run for this documentation-only change.
- **Outcome:** `docs/DESIGN.md` documents the current behavior and limitations.

## 12. This AI-usage record

- **Objective:** Record the actual prompts, AI work, user decisions, changed files, and verification evidence.
- **Prompt used:** “Create docs/AI_USAGE.md documenting my actual AI-assisted engineering workflow for this assessment. Use the conversation prompts and the actual repository changes as evidence.”
- **AI response:** Created this activity log using prompt excerpts, workspace file inspection, and recorded test/format outputs.
- **Files affected:** `docs/AI_USAGE.md`.
- **Suggestions accepted:** The requested attribution and verification distinctions are included.
- **Suggestions modified:** Long prompts and responses are represented by verbatim prompt excerpts and clearly labeled response summaries.
- **Suggestions rejected:** None recorded.
- **Independent verification:** Workspace paths and `docs/DESIGN.md` were inspected while drafting. This documentation-only change was not followed by a test run.
- **Outcome:** The record distinguishes user requirements/decisions from AI-generated changes and does not claim that approval alone constitutes verification.

## 13. Swagger UI and OpenAPI

- **Objective:** Let the user explore and call the API through Swagger UI.
- **Prompt used:** “can we configure openApi to test from swagger”
- **AI response:** Added Swashbuckle to serve Swagger UI and an OpenAPI document in Development and Testing, kept those endpoints disabled in Production, and documented the local Swagger URL.
- **Files affected:** `src/CharlesSchwabAI.Api/CharlesSchwabAI.Api.csproj`, `src/CharlesSchwabAI.Api/Program.cs`, `tests/CharlesSchwabAI.Tests/EnrollmentApiTests.cs`, `README.md`, `docs/DESIGN.md`, `docs/TEST_EVIDENCE.md`, and this file.
- **Suggestions accepted:** The user requested Swagger/OpenAPI configuration for interactive API testing.
- **Suggestions modified:** Swagger was limited to Development and Testing rather than being exposed in Production.
- **Suggestions rejected:** None recorded.
- **Independent verification:** In a clean temporary source copy, .NET SDK 10.0.404 ran the full suite: 28 passed, 0 failed, 0 skipped. Formatting verification also passed. A Development smoke test returned HTTP 200 from `/swagger`; the OpenAPI 3.0.4 document included the enrollment path. An in-place test attempt was blocked by the user's running API locking build output, so validation was rerun in the temporary copy.
- **Outcome:** Swagger UI is available at `/swagger` in Development and Testing. Production availability was not separately tested; the environment check in `Program.cs` excludes Production.

## Verification ledger

Verification commands below were actually executed using the temporary .NET 10 SDK at `%TEMP%\dotnet-sdk10-next\dotnet.exe`; a system-wide .NET SDK was unavailable.

**V1 — concurrency stage**

```powershell
& "$env:TEMP\dotnet-sdk10-next\dotnet.exe" test "D:\AIRepo\CharlesSchwabAI\tests\CharlesSchwabAI.Tests\CharlesSchwabAI.Tests.csproj" --no-restore
```

Result: 19 passed, 0 failed, 0 skipped. The concurrency-filtered tests also passed in five consecutive runs (six tests per run).

**V2 — acceptance-test stage**

The same test command was executed after acceptance-test additions.

Result: 22 passed, 0 failed, 0 skipped.

**V3 — after selected review feedback**

```powershell
& "$env:TEMP\dotnet-sdk10-next\dotnet.exe" test "D:\AIRepo\CharlesSchwabAI\tests\CharlesSchwabAI.Tests\CharlesSchwabAI.Tests.csproj" --no-restore
```

Result: 27 passed, 0 failed, 0 skipped.

**V4 — after Swagger/OpenAPI support**

The solution test command was run in a clean temporary source copy with the .NET SDK 10.0.404.

Result: 28 passed, 0 failed, 0 skipped. The Swagger smoke test returned HTTP 200 for `/swagger` and confirmed the OpenAPI document contains the enrollment operation path.

**F1 — formatting verification**

```powershell
& "$env:TEMP\dotnet-sdk10-next\dotnet.exe" format "D:\AIRepo\CharlesSchwabAI\CharlesSchwabAI.sln" --verify-no-changes --no-restore
```

Result: exited successfully with no formatting changes reported.
