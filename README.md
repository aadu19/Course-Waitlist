# Course Enrollment and FIFO Waitlist

## Overview

This .NET 10 ASP.NET Core API manages course offerings, capacity-limited learner enrollment, prerequisite eligibility, and FIFO waitlists. Enrollment and promotion state is persisted in SQLite with Entity Framework Core.

## Problem and scope

Eligible learners enroll when an offering has a seat; otherwise they join its waitlist. When an enrolled learner drops, the earliest eligible waitlisted learner is promoted. The implementation also handles duplicate requests, invalid operations, and concurrent enrollment/drop operations.

Included: catalog setup, recorded course completions, offerings, enrollment, drop, waitlist inspection, and eligible promotion.

Excluded: authentication/authorization, terms and scheduling, grades, verification of course-completion provenance, registration history, and a production-scale multi-node persistence layer. The API has no course or capacity update endpoint.

## Business rules and assumptions

- Offering capacity must be positive and is set at creation.
- A learner may have at most one active registration per offering: `Enrolled` or `Waitlisted`.
- Learners must have recorded completions for every prerequisite before enrolling or waitlisting.
- Waitlist order follows registration ID order. Positions are calculated for responses and are not stored.
- Promotion skips ineligible learners but retains their waitlist entries and relative order.
- Dropping a waitlisted learner removes that entry without promoting another learner.
- Dropping an enrolled learner and promotion happen in one transaction.
- Course completions are recorded through the catalog API; the application does not validate how they were earned. Self-prerequisites are rejected, but multi-course prerequisite cycles are not checked.

## Technology and architecture

- .NET 10 / ASP.NET Core controllers
- EF Core 10 with SQLite
- xUnit service and HTTP integration tests

`EnrollmentsController` exposes enrollment, drop, and waitlist endpoints. `EnrollmentService` implements registration, eligibility, FIFO, and transactional state changes behind `IEnrollmentService`. `CatalogService` manages learners, courses, offerings, prerequisites, and completions. Services use `EnrollmentDbContext` directly; there is no separate repository layer.

Enrollment and drop/promotion use serializable database transactions. SQLite serializes writers, which protects these state transitions but limits write throughput. SQLite lock contention is returned as `503 Service Unavailable` with `Retry-After: 1`; the API does not retry automatically.

## Repository structure

```text
CharlesSchwabAI.sln
src/
  CharlesSchwabAI.Api/
    Controllers/
    Data/
    Domain/
    Middleware/
    Models/
    Services/
tests/
  CharlesSchwabAI.Tests/
docs/
  DESIGN.md
  TEST_EVIDENCE.md
  AI_USAGE.md
```

## Prerequisites

- .NET 10 SDK
- PowerShell for the commands and API example below
- No separately installed or hosted SQLite server is required

## Build and run

Run these commands from the repository root:

```powershell
dotnet restore .\CharlesSchwabAI.sln
dotnet build .\CharlesSchwabAI.sln --no-restore
```

Start the API on a known local address:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ASPNETCORE_URLS = "http://localhost:5000"
dotnet run --no-launch-profile --project .\src\CharlesSchwabAI.Api\CharlesSchwabAI.Api.csproj
```

Open Swagger UI at `http://localhost:5000/swagger` to explore and call the API. The OpenAPI document is available at `/swagger/v1/swagger.json`. Swagger is enabled only in Development and Testing environments.

The application creates `enrollment.db` in its current working directory at startup using EF Core `EnsureCreatedAsync`. The default connection string sets a 30-second SQLite timeout. Schema migrations are not configured.

## API workflow and sample

The following PowerShell example creates one course, two learners, and a capacity-one offering, then demonstrates enrollment and waitlisting:

Run it against a fresh database, or choose a course code that is not already present.

```powershell
$baseUrl = "http://localhost:5000"

$course = Invoke-RestMethod -Method Post -Uri "$baseUrl/api/courses" `
    -ContentType "application/json" `
    -Body (@{ code = "CS101"; title = "Foundations" } | ConvertTo-Json)

$learner1 = Invoke-RestMethod -Method Post -Uri "$baseUrl/api/learners" `
    -ContentType "application/json" `
    -Body (@{ name = "Ada" } | ConvertTo-Json)

$learner2 = Invoke-RestMethod -Method Post -Uri "$baseUrl/api/learners" `
    -ContentType "application/json" `
    -Body (@{ name = "Grace" } | ConvertTo-Json)

$offering = Invoke-RestMethod -Method Post -Uri "$baseUrl/api/offerings" `
    -ContentType "application/json" `
    -Body (@{ courseId = $course.id; capacity = 1 } | ConvertTo-Json)

Invoke-RestMethod -Method Post `
    -Uri "$baseUrl/api/offerings/$($offering.id)/enrollments" `
    -ContentType "application/json" `
    -Body (@{ learnerId = $learner1.id } | ConvertTo-Json)

Invoke-RestMethod -Method Post `
    -Uri "$baseUrl/api/offerings/$($offering.id)/enrollments" `
    -ContentType "application/json" `
    -Body (@{ learnerId = $learner2.id } | ConvertTo-Json)
```

The first enrollment returns an `EnrollmentResult` like:

```json
{
  "status": "Enrolled",
  "waitlistPosition": null
}
```

The second returns:

```json
{
  "status": "Waitlisted",
  "waitlistPosition": 1
}
```

The values above illustrate response shapes; generated IDs depend on the database. Drop the first learner to promote the waiter:

```powershell
Invoke-RestMethod -Method Delete `
    -Uri "$baseUrl/api/offerings/$($offering.id)/enrollments/$($learner1.id)"
```

The response contains `wasWaitlisted: false` and the promoted learner's ID in `promotedLearnerId`. Use `GET /api/offerings/{offeringId}/waitlist` to inspect the ordered queue and `GET /api/offerings/{offeringId}` to inspect capacity and counts.

Other setup endpoints:

| Method and route | Purpose |
|---|---|
| `GET /` | Service status |
| `GET /api/courses/{courseId}` | Read a course and its prerequisites |
| `POST /api/courses/{courseId}/prerequisites/{prerequisiteCourseId}` | Add a prerequisite |
| `GET /api/learners/{learnerId}` | Read a learner |
| `POST /api/learners/{learnerId}/completed-courses/{courseId}` | Record a completion |
| `DELETE /api/offerings/{offeringId}/enrollments/{learnerId}` | Drop an enrolled or waitlisted registration |

Request validation returns `400`; missing entities or registrations return `404`; duplicate active registrations return `409`; unmet prerequisites return `422`. SQLite lock contention returns `503` with a `Retry-After` header. Domain errors include a JSON body with a code in `title` and details in `detail`.

## Tests

Run the xUnit service and API integration tests from the repository root:

```powershell
dotnet test .\CharlesSchwabAI.sln
```

The latest recorded run used .NET SDK 10.0.404 and reported 28 passed, 0 failed, and 0 skipped. See [docs/TEST_EVIDENCE.md](docs/TEST_EVIDENCE.md) for commands, acceptance-criteria traceability, concurrency results, and remaining test gaps.

## Known limitations

- SQLite is a single-writer database; this design is intended for an assessment-scale deployment, not high-throughput multi-node use.
- Clients must handle lock-contention `503` responses; there is no automatic retry policy.
- `EnsureCreatedAsync` creates a new schema but does not manage upgrades to an existing database; use migrations before evolving a deployed schema.
- Capacity is checked by service transactions; the database does not enforce a cross-row enrolled-count limit for writes that bypass the service.
- Dropped registrations are deleted, and prerequisite cycles and completion provenance are not validated.

## Further documentation

- [Design specification](docs/DESIGN.md)
- [Test evidence and traceability](docs/TEST_EVIDENCE.md)
- [AI-assisted engineering record](docs/AI_USAGE.md)
