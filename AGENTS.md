# Engineering Instructions

These instructions apply to the course enrollment and FIFO waitlist assessment.

## Understand and preserve the project

- Inspect the relevant source, tests, and documentation before changing code. Trace callers and existing behavior rather than assuming how a feature works.
- Preserve the existing .NET 10, ASP.NET Core, EF Core/SQLite, and xUnit conventions and the current controller, service, and `EnrollmentDbContext` boundaries.
- Services currently use `EnrollmentDbContext` directly; do not introduce a repository layer or a different architecture without an explicit requirement.
- Keep changes within the assessment scope. Do not silently change business requirements or documented behavior. Ask for clarification when a requirement is ambiguous and materially affects behavior.

## Implementation and business rules

- Prefer straightforward, maintainable C# that follows the surrounding code style. Avoid unnecessary abstractions, dependencies, infrastructure, and unrelated cleanup.
- Preserve the established rules: capacity is positive and must never be exceeded; a learner has at most one active registration per offering; prerequisite eligibility is required to enroll or waitlist; and waitlist promotion follows FIFO order.
- Promotion must select the earliest eligible waiter. Skip currently ineligible waitlisted learners without removing them or changing the relative order of remaining waiters.
- Keep enrollment, drop, and any resulting promotion consistent and atomic. Review the concurrency implications of every state-changing operation; collection-level thread safety alone is not sufficient.
- Preserve the existing SQLite transaction and lock-contention behavior unless an approved requirement calls for a change. Do not add distributed locking or automatic retries without justification and approval.
- Explain significant design or business-rule decisions, including any approved deviations from existing behavior.

## Tests and verification

- Add or update focused xUnit tests whenever business logic changes. Cover affected success, failure, boundary, and concurrency behavior as appropriate.
- Run the relevant tests after changes; use the solution commands from the repository root when validating the full project:

  ```powershell
  dotnet build .\CharlesSchwabAI.sln --no-restore
  dotnet test .\CharlesSchwabAI.sln
  ```

- Report only commands actually run and their observed results. Never invent test counts, claim tests passed without running them, or claim verification based on inspection alone. Explicitly identify checks not run.

## Security and source control

- Never add, expose, or commit secrets, credentials, private keys, or machine-specific sensitive configuration. Use safe local configuration mechanisms where needed.
- Do not create commits, amend commits, or otherwise commit changes unless the user explicitly requests it.

## Required completion summary

After each implementation task, provide a concise summary containing:

1. Modified files and the purpose of each.
2. Significant implementation or design decisions.
3. Tests and other verification actually performed, with results; identify anything not verified.
