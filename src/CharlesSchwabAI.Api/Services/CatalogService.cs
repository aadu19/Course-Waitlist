using CharlesSchwabAI.Api.Data;
using CharlesSchwabAI.Api.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CharlesSchwabAI.Api.Services;

public sealed class CatalogService(EnrollmentDbContext database)
{
    public async Task<Learner> CreateLearnerAsync(string name, CancellationToken cancellationToken)
    {
        var normalizedName = name.Trim();
        if (normalizedName.Length == 0)
        {
            throw new DomainException(400, "invalid_learner_name", "Learner name cannot be blank.");
        }

        var learner = new Learner { Name = normalizedName };
        database.Learners.Add(learner);
        await database.SaveChangesAsync(cancellationToken);
        return learner;
    }

    public async Task<Learner?> GetLearnerAsync(int learnerId, CancellationToken cancellationToken) =>
        await database.Learners.AsNoTracking()
            .SingleOrDefaultAsync(learner => learner.Id == learnerId, cancellationToken);

    public async Task<Course> CreateCourseAsync(
        string code,
        string title,
        CancellationToken cancellationToken)
    {
        var normalizedCode = code.Trim().ToUpperInvariant();
        var normalizedTitle = title.Trim();
        if (normalizedCode.Length == 0 || normalizedTitle.Length == 0)
        {
            throw new DomainException(400, "invalid_course", "Course code and title cannot be blank.");
        }

        if (await database.Courses.AnyAsync(course => course.Code == normalizedCode, cancellationToken))
        {
            throw new DomainException(409, "course_code_exists", "A course with that code already exists.");
        }

        var course = new Course { Code = normalizedCode, Title = normalizedTitle };
        database.Courses.Add(course);
        await SaveChangesWithUniqueConflictAsync(
            "course_code_exists",
            "A course with that code already exists.",
            cancellationToken);
        return course;
    }

    public async Task<Course?> GetCourseAsync(int courseId, CancellationToken cancellationToken) =>
        await database.Courses.AsNoTracking()
            .Include(course => course.Prerequisites)
            .SingleOrDefaultAsync(course => course.Id == courseId, cancellationToken);

    public async Task AddPrerequisiteAsync(
        int courseId,
        int prerequisiteCourseId,
        CancellationToken cancellationToken)
    {
        if (courseId == prerequisiteCourseId)
        {
            throw new DomainException(422, "self_prerequisite", "A course cannot require itself.");
        }

        if (!await database.Courses.AnyAsync(course => course.Id == courseId, cancellationToken)
            || !await database.Courses.AnyAsync(
                course => course.Id == prerequisiteCourseId,
                cancellationToken))
        {
            throw new DomainException(404, "course_not_found", "The course or prerequisite course was not found.");
        }

        if (await database.CoursePrerequisites.AnyAsync(
                prerequisite => prerequisite.CourseId == courseId
                    && prerequisite.PrerequisiteCourseId == prerequisiteCourseId,
                cancellationToken))
        {
            throw new DomainException(409, "prerequisite_exists", "That prerequisite is already configured.");
        }

        database.CoursePrerequisites.Add(new CoursePrerequisite
        {
            CourseId = courseId,
            PrerequisiteCourseId = prerequisiteCourseId
        });
        await SaveChangesWithUniqueConflictAsync(
            "prerequisite_exists",
            "That prerequisite is already configured.",
            cancellationToken);
    }

    public async Task<CourseOffering> CreateOfferingAsync(
        int courseId,
        int capacity,
        CancellationToken cancellationToken)
    {
        if (!await database.Courses.AnyAsync(course => course.Id == courseId, cancellationToken))
        {
            throw new DomainException(404, "course_not_found", "The course was not found.");
        }

        var offering = new CourseOffering { CourseId = courseId, Capacity = capacity };
        database.CourseOfferings.Add(offering);
        await database.SaveChangesAsync(cancellationToken);
        return offering;
    }

    public async Task<CourseOffering?> GetOfferingAsync(
        int offeringId,
        CancellationToken cancellationToken) =>
        await database.CourseOfferings.AsNoTracking()
            .Include(offering => offering.Registrations)
            .SingleOrDefaultAsync(offering => offering.Id == offeringId, cancellationToken);

    public async Task RecordCompletionAsync(
        int learnerId,
        int courseId,
        CancellationToken cancellationToken)
    {
        if (!await database.Learners.AnyAsync(learner => learner.Id == learnerId, cancellationToken))
        {
            throw new DomainException(404, "learner_not_found", "The learner was not found.");
        }

        if (!await database.Courses.AnyAsync(course => course.Id == courseId, cancellationToken))
        {
            throw new DomainException(404, "course_not_found", "The course was not found.");
        }

        if (await database.CourseCompletions.AnyAsync(
                completion => completion.LearnerId == learnerId && completion.CourseId == courseId,
                cancellationToken))
        {
            throw new DomainException(409, "completion_exists", "That course completion is already recorded.");
        }

        database.CourseCompletions.Add(new LearnerCourseCompletion
        {
            LearnerId = learnerId,
            CourseId = courseId,
            CompletedAtUtc = DateTime.UtcNow
        });
        await SaveChangesWithUniqueConflictAsync(
            "completion_exists",
            "That course completion is already recorded.",
            cancellationToken);
    }

    private async Task SaveChangesWithUniqueConflictAsync(
        string conflictCode,
        string conflictMessage,
        CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsSqliteUniqueConstraintViolation(exception))
        {
            throw new DomainException(409, conflictCode, conflictMessage);
        }
    }

    private static bool IsSqliteUniqueConstraintViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqliteException sqliteException
                && sqliteException.SqliteErrorCode == 19
                && sqliteException.SqliteExtendedErrorCode is 1555 or 2067)
            {
                return true;
            }
        }

        return false;
    }
}
