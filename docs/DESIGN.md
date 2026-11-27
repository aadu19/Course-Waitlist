# Course Enrollment and FIFO Waitlist

## 1. Problem and scope

The API registers a learner in a course offering when capacity is available; otherwise, it queues the eligible learner. Dropping an enrollment frees a seat and promotes eligible waitlisted learners. This document describes the current ASP.NET Core, EF Core, and SQLite implementation. It does not specify authentication, course scheduling, grading, or enrollment history.

## 2. Service boundary and responsibilities

- `EnrollmentsController` exposes enrollment, drop, and waitlist HTTP endpoints and maps service results to responses.
- `IEnrollmentService` defines those operations. `EnrollmentService` owns registration checks, prerequisite decisions, FIFO ordering, and enrollment/drop/promotion transactions.
- `CatalogService` creates and reads learners, courses, offerings, prerequisites, and course completions. It also validates catalog inputs and maps SQLite uniqueness conflicts to domain conflicts.
- `EnrollmentDbContext` is the persistence boundary: services use EF Core `DbSet`s directly. There is no separate repository layer.
- `DomainExceptionMiddleware` maps domain errors to HTTP responses and SQLite busy/locked errors to `503 Service Unavailable`.
- Swashbuckle serves Swagger UI and the OpenAPI document in Development and Testing environments; these endpoints are not enabled in Production.

## 3. Domain and persistence model

- `Learner` has recorded `LearnerCourseCompletion` rows.
- `Course` has `CoursePrerequisite` rows that reference prerequisite courses.
- `CourseOffering` references one course and has a positive `Capacity`. Capacity is set when the offering is created; there is no capacity-update endpoint.
- `CourseRegistration` relates one learner to one offering and has `Enrolled` or `Waitlisted` status, plus a generated integer ID and creation timestamp.

The database has a positive-capacity check constraint, a unique `(OfferingId, LearnerId)` registration index, composite keys for prerequisites and completions, and an index supporting offering/status/ID lookups. A dropped registration is deleted; there is no registration history.

The application uses EF Core with SQLite. At startup, `EnsureCreatedAsync` creates the schema; migrations are not currently used. The default file connection string has a 30-second timeout.

## 4. Enrollment workflow

`EnrollmentService.EnrollAsync` performs these steps in one serializable transaction:

1. Load the offering, its course prerequisites, and the learner's completed courses.
2. Return `404` if the offering or learner does not exist; return `409` if the learner already has an active registration for the offering.
3. Require every prerequisite course ID to appear among the learner's recorded completions; otherwise return `422`.
4. Promote eligible existing waitlisted learners if seats are available.
5. Count enrolled registrations and insert the learner as enrolled if below capacity, or waitlisted otherwise.
6. For a waitlisted result, calculate the position by counting waitlisted registrations with IDs up to the new registration ID. Commit and return `EnrollmentResult(Status, WaitlistPosition)`.

The controller returns the result as JSON. Request-model validation failures are handled by ASP.NET Core as `400 Bad Request`.

```mermaid
sequenceDiagram
    actor Learner
    participant API as EnrollmentsController
    participant Service as EnrollmentService
    participant DB as EF Core / SQLite
    Learner->>API: POST offering enrollment
    API->>Service: EnrollAsync(offeringId, learnerId)
    Service->>DB: Begin serializable transaction
    Service->>DB: Load offering, prerequisites, learner completions
    Service->>Service: Validate existence, duplicate, prerequisites
    Service->>DB: Promote eligible waiters if seats are available
    Service->>DB: Count enrolled; insert Enrolled or Waitlisted
    Service->>DB: Commit
    Service-->>API: EnrollmentResult
    API-->>Learner: Result or mapped error
```

## 5. Drop and FIFO promotion

`EnrollmentService.DropAsync` opens a serializable transaction and finds the learner's active registration. If none exists, it returns `404 registration_not_found`. It deletes the registration. If the deleted registration was waitlisted, it commits without promotion. If it was enrolled, it promotes eligible waitlisted learners before committing. `DropResult` reports whether the removed registration was waitlisted and the first promoted learner ID, if any.

The promotion helper counts current enrollments, loads waitlisted registrations ordered by generated registration ID, and scans in that order. Eligible learners are changed to `Enrolled` until available seats are filled. Ineligible learners are skipped without changing or deleting their rows, so they retain their relative FIFO order. If any learner is promoted, the status changes are saved in the same transaction as the drop.

```mermaid
sequenceDiagram
    actor Learner
    participant API as EnrollmentsController
    participant Service as EnrollmentService
    participant DB as EF Core / SQLite
    Learner->>API: DELETE offering enrollment
    API->>Service: DropAsync(offeringId, learnerId)
    Service->>DB: Begin serializable transaction
    Service->>DB: Find registration; delete and save within transaction
    alt Removed registration was enrolled
        Service->>DB: Count enrolled and load waitlist by ID
        loop Until seats are filled or queue is exhausted
            Service->>Service: Check learner prerequisites
            Note over Service: Skip ineligible learner; retain queue row
            Service->>Service: Mark eligible registration Enrolled
        end
        Service->>DB: Save promotions
    else Removed registration was waitlisted
        Note over Service: Do not promote
    end
    Service->>DB: Commit
    Service-->>API: DropResult
    API-->>Learner: Result or mapped error
```

## 6. Eligibility assumptions and invariants

- A learner is eligible when all prerequisite course IDs configured on the offering's course are present in that learner's recorded completions.
- Completion records are accepted by the catalog endpoint; the current implementation does not verify how a learner earned a completion.
- An ineligible waiter is skipped for promotion but retained in the queue.
- Capacity is positive by database check constraint. Enrollment and promotion count current enrolled registrations inside their transaction and do not intentionally exceed offering capacity.
- The unique offering/learner index allows only one active registration per learner and offering, regardless of status. A learner cannot be both enrolled and waitlisted for the same offering.
- FIFO order is the database-generated registration ID order, not a separately stored position. Positions are calculated for responses; they are not persisted.

## 7. Concurrency and error handling

Enrollment and drop/promotion use EF Core serializable transactions. SQLite serializes writers, so competing state-changing operations make their decisions against committed registration state. No application-level or distributed lock is used, and the transaction contains database work only.

SQLite is a single-writer persistence choice: contention can delay requests. SQLite `BUSY`/`LOCKED` errors are logged and returned as `503` with `Retry-After: 1`; the service does not retry automatically. Domain errors include missing offering/learner/registration (`404`), duplicate registration (`409`), and unmet prerequisites (`422`). Specific SQLite unique/primary-key conflicts in catalog creation are mapped to their corresponding `409` domain errors.

## 8. Decisions and trade-offs

- One registration row represents the learner's active state; dropping deletes it, keeping the model small but providing no audit trail.
- Generated registration IDs provide a simple stable FIFO key without storing or renumbering queue positions.
- Serializable SQLite transactions provide atomic decisions with minimal infrastructure, at the cost of serializing all database writers and limiting write throughput.
- Services use `EnrollmentDbContext` directly rather than adding repository abstractions for this assessment.

## 9. Known limitations and future risks

- The capacity invariant is enforced by service transactions, not by a database constraint across registration rows. Writes that bypass the service can violate it.
- SQLite write throughput is limited; clients must handle the reported `503` contention response. No retry policy is implemented.
- `EnsureCreatedAsync` does not evolve an existing schema; migrations would be needed for managed schema changes.
- Self-prerequisites are rejected, but multi-course prerequisite cycles are not detected.
- Dropped registrations are not retained for reporting or audit.
