using System.Data;
using CharlesSchwabAI.Api.Data;
using CharlesSchwabAI.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CharlesSchwabAI.Api.Services;

public sealed record EnrollmentResult(RegistrationStatus Status, int? WaitlistPosition);

public sealed record DropResult(bool WasWaitlisted, int? PromotedLearnerId);

public sealed class EnrollmentService(EnrollmentDbContext database) : IEnrollmentService
{
    public async Task<EnrollmentResult> EnrollAsync(
        int offeringId,
        int learnerId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var offering = await GetOfferingWithPrerequisitesAsync(offeringId, cancellationToken);
        var learner = await database.Learners
            .Include(item => item.CompletedCourses)
            .SingleOrDefaultAsync(item => item.Id == learnerId, cancellationToken);

        if (offering is null)
        {
            throw new DomainException(404, "offering_not_found", "The course offering was not found.");
        }

        if (learner is null)
        {
            throw new DomainException(404, "learner_not_found", "The learner was not found.");
        }

        if (await database.Registrations.AnyAsync(
                registration => registration.OfferingId == offeringId
                    && registration.LearnerId == learnerId,
                cancellationToken))
        {
            throw new DomainException(
                409,
                "registration_exists",
                "The learner is already enrolled or waitlisted for this offering.");
        }

        var prerequisiteIds = offering.Course.Prerequisites
            .Select(prerequisite => prerequisite.PrerequisiteCourseId)
            .ToHashSet();
        if (!prerequisiteIds.IsSubsetOf(learner.CompletedCourses.Select(completion => completion.CourseId)))
        {
            throw new DomainException(
                422,
                "prerequisites_not_met",
                "The learner has not completed all prerequisite courses.");
        }

        await PromoteEligibleWaitlistAsync(offering, cancellationToken);

        var enrolledCount = await database.Registrations.CountAsync(
            registration => registration.OfferingId == offeringId
                && registration.Status == RegistrationStatus.Enrolled,
            cancellationToken);
        var status = enrolledCount < offering.Capacity
            ? RegistrationStatus.Enrolled
            : RegistrationStatus.Waitlisted;
        var registration = new CourseRegistration
        {
            OfferingId = offeringId,
            LearnerId = learnerId,
            Status = status,
            CreatedAtUtc = DateTime.UtcNow
        };
        database.Registrations.Add(registration);
        await database.SaveChangesAsync(cancellationToken);

        int? waitlistPosition = null;
        if (status == RegistrationStatus.Waitlisted)
        {
            waitlistPosition = await database.Registrations.CountAsync(
                item => item.OfferingId == offeringId
                    && item.Status == RegistrationStatus.Waitlisted
                    && item.Id <= registration.Id,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new EnrollmentResult(status, waitlistPosition);
    }

    public async Task<DropResult> DropAsync(
        int offeringId,
        int learnerId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var registration = await database.Registrations.SingleOrDefaultAsync(
            item => item.OfferingId == offeringId && item.LearnerId == learnerId,
            cancellationToken);
        if (registration is null)
        {
            throw new DomainException(
                404,
                "registration_not_found",
                "The learner has no active registration for this offering.");
        }

        var wasWaitlisted = registration.Status == RegistrationStatus.Waitlisted;
        database.Registrations.Remove(registration);
        await database.SaveChangesAsync(cancellationToken);

        int? promotedLearnerId = null;
        if (!wasWaitlisted)
        {
            var offering = await GetOfferingWithPrerequisitesAsync(offeringId, cancellationToken);
            if (offering is null)
            {
                throw new DomainException(404, "offering_not_found", "The course offering was not found.");
            }

            promotedLearnerId = await PromoteEligibleWaitlistAsync(offering, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new DropResult(wasWaitlisted, promotedLearnerId);
    }

    public async Task<IReadOnlyList<(int LearnerId, string LearnerName)>> GetWaitlistAsync(
        int offeringId,
        CancellationToken cancellationToken)
    {
        if (!await database.CourseOfferings.AnyAsync(
                offering => offering.Id == offeringId,
                cancellationToken))
        {
            throw new DomainException(404, "offering_not_found", "The course offering was not found.");
        }

        var entries = await database.Registrations.AsNoTracking()
            .Where(registration => registration.OfferingId == offeringId
                && registration.Status == RegistrationStatus.Waitlisted)
            .OrderBy(registration => registration.Id)
            .Select(registration => new
            {
                registration.LearnerId,
                LearnerName = registration.Learner.Name
            })
            .ToListAsync(cancellationToken);
        return entries
            .Select(entry => (entry.LearnerId, entry.LearnerName))
            .ToArray();
    }

    private async Task<CourseOffering?> GetOfferingWithPrerequisitesAsync(
        int offeringId,
        CancellationToken cancellationToken) =>
        await database.CourseOfferings
            .Include(offering => offering.Course)
            .ThenInclude(course => course.Prerequisites)
            .SingleOrDefaultAsync(offering => offering.Id == offeringId, cancellationToken);

    private async Task<int?> PromoteEligibleWaitlistAsync(
        CourseOffering offering,
        CancellationToken cancellationToken)
    {
        var enrolledCount = await database.Registrations.CountAsync(
            registration => registration.OfferingId == offering.Id
                && registration.Status == RegistrationStatus.Enrolled,
            cancellationToken);
        var availableSeats = offering.Capacity - enrolledCount;
        if (availableSeats <= 0)
        {
            return null;
        }

        var prerequisiteIds = offering.Course.Prerequisites
            .Select(prerequisite => prerequisite.PrerequisiteCourseId)
            .ToHashSet();
        var waitlisted = await database.Registrations
            .Include(registration => registration.Learner)
            .ThenInclude(learner => learner.CompletedCourses)
            .Where(registration => registration.OfferingId == offering.Id
                && registration.Status == RegistrationStatus.Waitlisted)
            .OrderBy(registration => registration.Id)
            .ToListAsync(cancellationToken);

        int? firstPromotedLearnerId = null;
        foreach (var registration in waitlisted)
        {
            if (availableSeats == 0)
            {
                break;
            }

            var completedCourseIds = registration.Learner.CompletedCourses
                .Select(completion => completion.CourseId)
                .ToHashSet();
            if (!prerequisiteIds.IsSubsetOf(completedCourseIds))
            {
                continue;
            }

            registration.Status = RegistrationStatus.Enrolled;
            firstPromotedLearnerId ??= registration.LearnerId;
            availableSeats--;
        }

        if (firstPromotedLearnerId is not null)
        {
            await database.SaveChangesAsync(cancellationToken);
        }

        return firstPromotedLearnerId;
    }
}
