using CharlesSchwabAI.Api.Data;
using CharlesSchwabAI.Api.Domain;
using CharlesSchwabAI.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CharlesSchwabAI.Tests;

public sealed class EnrollmentServiceTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"course-enrollment-{Guid.NewGuid():N}.db");
    private readonly DbContextOptions<EnrollmentDbContext> _options;

    public EnrollmentServiceTests()
    {
        _options = new DbContextOptionsBuilder<EnrollmentDbContext>()
            .UseSqlite($"Data Source={_databasePath};Default Timeout=30")
            .Options;

        using var database = new EnrollmentDbContext(_options);
        database.Database.EnsureCreated();
    }

    [Fact]
    public async Task EnrollsWithinCapacityAndPromotesWaitlistInFifoOrder()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 3);

        var first = await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        var second = await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]);
        var third = await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[2]);

        Assert.Equal(RegistrationStatus.Enrolled, first.Status);
        Assert.Equal(RegistrationStatus.Waitlisted, second.Status);
        Assert.Equal(1, second.WaitlistPosition);
        Assert.Equal(2, third.WaitlistPosition);
        await using (var waitlistDatabase = CreateDatabase())
        {
            var waitlist = await new EnrollmentService(waitlistDatabase)
                .GetWaitlistAsync(scenario.OfferingId, default);
            Assert.Equal(
                [scenario.LearnerIds[1], scenario.LearnerIds[2]],
                waitlist.Select(item => item.LearnerId));
        }

        var drop = await DropAsync(scenario.OfferingId, scenario.LearnerIds[0]);

        Assert.Equal(scenario.LearnerIds[1], drop.PromotedLearnerId);
        await using var database = CreateDatabase();
        var registrations = await database.Registrations
            .Where(item => item.OfferingId == scenario.OfferingId)
            .ToListAsync();
        Assert.Contains(registrations, item =>
            item.LearnerId == scenario.LearnerIds[1]
                && item.Status == RegistrationStatus.Enrolled);
        Assert.Contains(registrations, item =>
            item.LearnerId == scenario.LearnerIds[2]
                && item.Status == RegistrationStatus.Waitlisted);
        Assert.Equal(1, registrations.Count(item => item.Status == RegistrationStatus.Enrolled));
        Assert.Equal(
            registrations.Count,
            registrations.Select(item => item.LearnerId).Distinct().Count());
    }

    [Fact]
    public async Task RejectsMissingPrerequisitesAndAllowsEnrollmentAfterCompletion()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 1, withPrerequisite: true);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]));
        Assert.Equal(422, error.StatusCode);
        Assert.Equal("prerequisites_not_met", error.Code);
        await using (var database = CreateDatabase())
        {
            Assert.Empty(await database.Registrations
                .Where(item => item.OfferingId == scenario.OfferingId)
                .ToListAsync());
        }

        await using (var database = CreateDatabase())
        {
            database.CourseCompletions.Add(new LearnerCourseCompletion
            {
                LearnerId = scenario.LearnerIds[0],
                CourseId = scenario.PrerequisiteCourseId,
                CompletedAtUtc = DateTime.UtcNow
            });
            await database.SaveChangesAsync();
        }

        var result = await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        Assert.Equal(RegistrationStatus.Enrolled, result.Status);
    }

    [Fact]
    public async Task RejectsLearnerWithoutPrerequisitesFromWaitlist()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 2, withPrerequisite: true);
        await AddPrerequisiteCompletionAsync(
            [scenario.LearnerIds[0]],
            scenario.PrerequisiteCourseId);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]));

        Assert.Equal(422, error.StatusCode);
        Assert.Equal("prerequisites_not_met", error.Code);
        await using var database = CreateDatabase();
        var registrations = await database.Registrations
            .Where(item => item.OfferingId == scenario.OfferingId)
            .ToListAsync();
        Assert.Single(registrations);
        Assert.Equal(scenario.LearnerIds[0], registrations[0].LearnerId);
        Assert.Equal(RegistrationStatus.Enrolled, registrations[0].Status);
    }

    [Fact]
    public async Task RejectsDuplicateActiveRegistration()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 1);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]));

        Assert.Equal(409, error.StatusCode);
        Assert.Equal("registration_exists", error.Code);
        await using var database = CreateDatabase();
        Assert.Equal(1, await database.Registrations.CountAsync(item =>
            item.OfferingId == scenario.OfferingId
                && item.LearnerId == scenario.LearnerIds[0]));
    }

    [Fact]
    public async Task RejectsDuplicateWaitlistEntry()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 2);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        var firstWaitlistResult = await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]));

        Assert.Equal(1, firstWaitlistResult.WaitlistPosition);
        Assert.Equal(409, error.StatusCode);
        await using var database = CreateDatabase();
        Assert.Equal(1, await database.Registrations.CountAsync(item =>
            item.OfferingId == scenario.OfferingId
                && item.Status == RegistrationStatus.Waitlisted));
    }

    [Fact]
    public async Task AllowsSameLearnerToRegisterForAnotherOffering()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 1);
        await using (var database = CreateDatabase())
        {
            database.CourseOfferings.Add(new CourseOffering
            {
                CourseId = await database.CourseOfferings
                    .Where(item => item.Id == scenario.OfferingId)
                    .Select(item => item.CourseId)
                    .SingleAsync(),
                Capacity = 1
            });
            await database.SaveChangesAsync();
        }

        await using var lookup = CreateDatabase();
        var secondOfferingId = await lookup.CourseOfferings
            .Where(item => item.Id != scenario.OfferingId)
            .Select(item => item.Id)
            .SingleAsync();

        var first = await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        var second = await EnrollAsync(secondOfferingId, scenario.LearnerIds[0]);

        Assert.Equal(RegistrationStatus.Enrolled, first.Status);
        Assert.Equal(RegistrationStatus.Enrolled, second.Status);
    }

    [Fact]
    public async Task DatabaseRejectsNonPositiveOfferingCapacity()
    {
        await using var database = CreateDatabase();
        var course = new Course { Code = $"CAP-{Guid.NewGuid():N}", Title = "Capacity test" };
        database.Courses.Add(course);
        await database.SaveChangesAsync();
        database.CourseOfferings.Add(new CourseOffering { CourseId = course.Id, Capacity = 0 });

        await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
    }

    [Fact]
    public async Task DatabaseRejectsDuplicateOfferingLearnerRegistration()
    {
        var scenario = await CreateScenarioAsync(capacity: 2, learnerCount: 1);
        await using var database = CreateDatabase();
        database.Registrations.Add(new CourseRegistration
        {
            OfferingId = scenario.OfferingId,
            LearnerId = scenario.LearnerIds[0],
            Status = RegistrationStatus.Enrolled,
            CreatedAtUtc = DateTime.UtcNow
        });
        await database.SaveChangesAsync();
        database.Registrations.Add(new CourseRegistration
        {
            OfferingId = scenario.OfferingId,
            LearnerId = scenario.LearnerIds[0],
            Status = RegistrationStatus.Waitlisted,
            CreatedAtUtc = DateTime.UtcNow
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
    }

    [Fact]
    public async Task ConcurrentDuplicateCourseCreationReturnsConflict()
    {
        var code = $"DUP-{Guid.NewGuid():N}".ToUpperInvariant();
        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, 2).Select(async _ =>
        {
            await start.Task;
            await using var database = CreateDatabase();
            try
            {
                await new CatalogService(database).CreateCourseAsync(code, "Duplicate", default);
                return (Exception?)null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }).ToArray();
        start.SetResult(true);
        var results = await Task.WhenAll(attempts);

        Assert.Single(results, result => result is null);
        var conflict = Assert.IsType<DomainException>(Assert.Single(results, result => result is not null));
        Assert.Equal("course_code_exists", conflict.Code);
        await using var finalDatabase = CreateDatabase();
        Assert.Equal(1, await finalDatabase.Courses.CountAsync(course => course.Code == code));
    }

    [Fact]
    public async Task ConcurrentDuplicatePrerequisiteCreationReturnsConflict()
    {
        int courseId;
        int prerequisiteCourseId;
        await using (var database = CreateDatabase())
        {
            var course = new Course { Code = "PREREQ-TARGET", Title = "Target" };
            var prerequisite = new Course { Code = "PREREQ-BASE", Title = "Prerequisite" };
            database.Courses.AddRange(course, prerequisite);
            await database.SaveChangesAsync();
            courseId = course.Id;
            prerequisiteCourseId = prerequisite.Id;
        }

        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, 2).Select(async _ =>
        {
            await start.Task;
            await using var database = CreateDatabase();
            try
            {
                await new CatalogService(database)
                    .AddPrerequisiteAsync(courseId, prerequisiteCourseId, default);
                return (Exception?)null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }).ToArray();
        start.SetResult(true);
        var results = await Task.WhenAll(attempts);

        Assert.Single(results, result => result is null);
        var conflict = Assert.IsType<DomainException>(Assert.Single(results, result => result is not null));
        Assert.Equal("prerequisite_exists", conflict.Code);
        await using var finalDatabase = CreateDatabase();
        Assert.Equal(1, await finalDatabase.CoursePrerequisites.CountAsync(item =>
            item.CourseId == courseId && item.PrerequisiteCourseId == prerequisiteCourseId));
    }

    [Fact]
    public async Task ConcurrentDuplicateCompletionCreationReturnsConflict()
    {
        int learnerId;
        int courseId;
        await using (var database = CreateDatabase())
        {
            var learner = new Learner { Name = "Completed learner" };
            var course = new Course { Code = "COMPLETED", Title = "Completed course" };
            database.AddRange(learner, course);
            await database.SaveChangesAsync();
            learnerId = learner.Id;
            courseId = course.Id;
        }

        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, 2).Select(async _ =>
        {
            await start.Task;
            await using var database = CreateDatabase();
            try
            {
                await new CatalogService(database).RecordCompletionAsync(learnerId, courseId, default);
                return (Exception?)null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }).ToArray();
        start.SetResult(true);
        var results = await Task.WhenAll(attempts);

        Assert.Single(results, result => result is null);
        var conflict = Assert.IsType<DomainException>(Assert.Single(results, result => result is not null));
        Assert.Equal("completion_exists", conflict.Code);
        await using var finalDatabase = CreateDatabase();
        Assert.Equal(1, await finalDatabase.CourseCompletions.CountAsync(item =>
            item.LearnerId == learnerId && item.CourseId == courseId));
    }

    [Fact]
    public async Task RepeatedDropReturnsNotFoundWithoutPromotingAgain()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 2);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]);

        var firstDrop = await DropAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        var repeatedDrop = await Assert.ThrowsAsync<DomainException>(
            () => DropAsync(scenario.OfferingId, scenario.LearnerIds[0]));

        Assert.Equal(scenario.LearnerIds[1], firstDrop.PromotedLearnerId);
        Assert.Equal(404, repeatedDrop.StatusCode);
        Assert.Equal("registration_not_found", repeatedDrop.Code);
        await using var database = CreateDatabase();
        Assert.Equal(1, await database.Registrations.CountAsync(item =>
            item.OfferingId == scenario.OfferingId
                && item.Status == RegistrationStatus.Enrolled));
    }

    [Fact]
    public async Task DroppingWithoutWaitlistLeavesTheSeatAvailable()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 2);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);

        var drop = await DropAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        var nextEnrollment = await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]);

        Assert.False(drop.WasWaitlisted);
        Assert.Null(drop.PromotedLearnerId);
        Assert.Equal(RegistrationStatus.Enrolled, nextEnrollment.Status);
        await using var database = CreateDatabase();
        Assert.Equal(1, await database.Registrations.CountAsync(item =>
            item.OfferingId == scenario.OfferingId
                && item.Status == RegistrationStatus.Enrolled));
    }

    [Fact]
    public async Task DroppingUnknownLearnerReturnsNotFoundWithoutChangingState()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 1);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => DropAsync(scenario.OfferingId, int.MaxValue));

        Assert.Equal(404, error.StatusCode);
        Assert.Equal("registration_not_found", error.Code);
        await using var database = CreateDatabase();
        Assert.Equal(1, await database.Registrations.CountAsync(item =>
            item.OfferingId == scenario.OfferingId
                && item.Status == RegistrationStatus.Enrolled));
    }

    [Fact]
    public async Task SkipsWaitlistedLearnersWhoAreNoLongerEligible()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 4, withPrerequisite: true);
        await AddPrerequisiteCompletionAsync(scenario.LearnerIds, scenario.PrerequisiteCourseId);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[2]);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[3]);

        await using (var database = CreateDatabase())
        {
            var completion = await database.CourseCompletions.SingleAsync(item =>
                item.LearnerId == scenario.LearnerIds[1]
                    && item.CourseId == scenario.PrerequisiteCourseId);
            database.CourseCompletions.Remove(completion);
            await database.SaveChangesAsync();
        }

        var result = await DropAsync(scenario.OfferingId, scenario.LearnerIds[0]);

        Assert.Equal(scenario.LearnerIds[2], result.PromotedLearnerId);
        await using var finalDatabase = CreateDatabase();
        var registrations = await finalDatabase.Registrations
            .Where(item => item.OfferingId == scenario.OfferingId)
            .ToListAsync();
        Assert.Contains(registrations, item =>
            item.LearnerId == scenario.LearnerIds[1]
                && item.Status == RegistrationStatus.Waitlisted);
        Assert.Contains(registrations, item =>
            item.LearnerId == scenario.LearnerIds[2]
                && item.Status == RegistrationStatus.Enrolled);
        Assert.Contains(registrations, item =>
            item.LearnerId == scenario.LearnerIds[3]
                && item.Status == RegistrationStatus.Waitlisted);
        var waitlist = await new EnrollmentService(finalDatabase)
            .GetWaitlistAsync(scenario.OfferingId, default);
        Assert.Equal(
            [scenario.LearnerIds[1], scenario.LearnerIds[3]],
            waitlist.Select(item => item.LearnerId));
    }

    [Fact]
    public async Task ConcurrentEnrollmentsNeverExceedOfferingCapacity()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 2);

        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var enrollments = scenario.LearnerIds.Select(async learnerId =>
        {
            await start.Task;
            return await EnrollAsync(scenario.OfferingId, learnerId);
        }).ToArray();
        start.SetResult(true);
        var results = await Task.WhenAll(enrollments);

        Assert.Single(results, result => result.Status == RegistrationStatus.Enrolled);
        Assert.Single(results, result => result.Status == RegistrationStatus.Waitlisted);
        await using var database = CreateDatabase();
        Assert.Equal(1, await database.Registrations.CountAsync(item =>
            item.OfferingId == scenario.OfferingId
                && item.Status == RegistrationStatus.Enrolled));
    }

    [Fact]
    public async Task ConcurrentDuplicateEnrollmentCreatesOnlyOneRegistration()
    {
        var scenario = await CreateScenarioAsync(capacity: 2, learnerCount: 1);

        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, 2).Select(async _ =>
        {
            await start.Task;
            try
            {
                await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
                return (Exception?)null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }).ToArray();
        start.SetResult(true);
        var results = await Task.WhenAll(attempts);

        Assert.Single(results, result => result is null);
        Assert.Single(results, result => result is DomainException
        {
            StatusCode: 409,
            Code: "registration_exists"
        });
        await using var database = CreateDatabase();
        Assert.Equal(1, await database.Registrations.CountAsync(item =>
            item.OfferingId == scenario.OfferingId));
    }

    [Fact]
    public async Task ConcurrentDropsPromoteAtMostOneWaitlistedLearner()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 3);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[2]);

        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var drops = Enumerable.Range(0, 2).Select(async _ =>
        {
            await start.Task;
            try
            {
                return (Result: (DropResult?)await DropAsync(
                    scenario.OfferingId,
                    scenario.LearnerIds[0]), Error: (DomainException?)null);
            }
            catch (DomainException exception)
            {
                return (Result: (DropResult?)null, Error: exception);
            }
        }).ToArray();
        start.SetResult(true);
        var results = await Task.WhenAll(drops);

        Assert.Single(results, result => result.Result is not null);
        Assert.Single(results, result => result.Error is { StatusCode: 404 });
        await using var database = CreateDatabase();
        Assert.Equal(1, await database.Registrations.CountAsync(item =>
            item.OfferingId == scenario.OfferingId
                && item.Status == RegistrationStatus.Enrolled));
    }

    [Fact]
    public async Task ConcurrentDropsForDifferentLearnersPromoteAWaitlistedLearnerOnlyOnce()
    {
        var scenario = await CreateScenarioAsync(capacity: 2, learnerCount: 3);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[2]);

        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var drops = scenario.LearnerIds.Take(2).Select(async learnerId =>
        {
            await start.Task;
            return await DropAsync(scenario.OfferingId, learnerId);
        }).ToArray();
        start.SetResult(true);
        var results = await Task.WhenAll(drops);

        Assert.Single(results, result => result.PromotedLearnerId == scenario.LearnerIds[2]);
        Assert.Single(results, result => result.PromotedLearnerId is null);
        await using var database = CreateDatabase();
        var registrations = await database.Registrations
            .Where(item => item.OfferingId == scenario.OfferingId)
            .ToListAsync();
        Assert.Single(registrations);
        Assert.Equal(scenario.LearnerIds[2], registrations[0].LearnerId);
        Assert.Equal(RegistrationStatus.Enrolled, registrations[0].Status);
    }

    [Fact]
    public async Task ConcurrentWaitlistJoinsReceiveUniquePositionsInPersistedFifoOrder()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 12);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);

        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var joins = scenario.LearnerIds.Skip(1).Select(async learnerId =>
        {
            await start.Task;
            var result = await EnrollAsync(scenario.OfferingId, learnerId);
            return (LearnerId: learnerId, Result: result);
        }).ToArray();
        start.SetResult(true);
        var results = await Task.WhenAll(joins);

        Assert.All(results, result => Assert.Equal(RegistrationStatus.Waitlisted, result.Result.Status));
        Assert.Equal(
            Enumerable.Range(1, scenario.LearnerIds.Length - 1),
            results.Select(result => result.Result.WaitlistPosition!.Value).Order());

        await using var database = CreateDatabase();
        var waitlist = await new EnrollmentService(database)
            .GetWaitlistAsync(scenario.OfferingId, default);
        var positionByLearner = results.ToDictionary(
            result => result.LearnerId,
            result => result.Result.WaitlistPosition);
        for (var index = 0; index < waitlist.Count; index++)
        {
            Assert.Equal(index + 1, positionByLearner[waitlist[index].LearnerId]);
        }
    }

    [Fact]
    public async Task ConcurrentEnrollmentAndDropPreserveFifoPromotionAndCapacity()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 3);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]);

        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var drop = Task.Run(async () =>
        {
            await start.Task;
            return await DropAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        });
        var enroll = Task.Run(async () =>
        {
            await start.Task;
            return await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[2]);
        });
        start.SetResult(true);
        await Task.WhenAll(drop, enroll);
        var dropResult = await drop;
        var enrollResult = await enroll;

        Assert.Equal(scenario.LearnerIds[1], dropResult.PromotedLearnerId);
        Assert.Equal(RegistrationStatus.Waitlisted, enrollResult.Status);
        await using var database = CreateDatabase();
        var registrations = await database.Registrations
            .Where(item => item.OfferingId == scenario.OfferingId)
            .ToListAsync();
        Assert.Equal(1, registrations.Count(item => item.Status == RegistrationStatus.Enrolled));
        Assert.Equal(1, registrations.Count(item => item.Status == RegistrationStatus.Waitlisted));
        Assert.Contains(registrations, item =>
            item.LearnerId == scenario.LearnerIds[1]
                && item.Status == RegistrationStatus.Enrolled);
        Assert.Contains(registrations, item =>
            item.LearnerId == scenario.LearnerIds[2]
                && item.Status == RegistrationStatus.Waitlisted);
    }

    [Fact]
    public async Task FailedPromotionRollsBackTheDrop()
    {
        var scenario = await CreateScenarioAsync(capacity: 1, learnerCount: 2);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[0]);
        await EnrollAsync(scenario.OfferingId, scenario.LearnerIds[1]);

        await using (var database = CreateDatabase())
        {
            await database.Database.ExecuteSqlRawAsync(
                """
                CREATE TRIGGER RejectWaitlistPromotion
                BEFORE UPDATE OF Status ON Registrations
                WHEN OLD.Status = 1 AND NEW.Status = 0
                BEGIN
                    SELECT RAISE(ABORT, 'promotion failed');
                END;
                """);
        }

        await Assert.ThrowsAsync<DbUpdateException>(
            () => DropAsync(scenario.OfferingId, scenario.LearnerIds[0]));

        await using var finalDatabase = CreateDatabase();
        var registrations = await finalDatabase.Registrations
            .Where(item => item.OfferingId == scenario.OfferingId)
            .ToListAsync();
        Assert.Contains(registrations, item =>
            item.LearnerId == scenario.LearnerIds[0]
                && item.Status == RegistrationStatus.Enrolled);
        Assert.Contains(registrations, item =>
            item.LearnerId == scenario.LearnerIds[1]
                && item.Status == RegistrationStatus.Waitlisted);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }
    }

    private EnrollmentDbContext CreateDatabase() => new(_options);

    private async Task<EnrollmentResult> EnrollAsync(int offeringId, int learnerId)
    {
        await using var database = CreateDatabase();
        return await new EnrollmentService(database).EnrollAsync(offeringId, learnerId, default);
    }

    private async Task<DropResult> DropAsync(int offeringId, int learnerId)
    {
        await using var database = CreateDatabase();
        return await new EnrollmentService(database).DropAsync(offeringId, learnerId, default);
    }

    private async Task<Scenario> CreateScenarioAsync(
        int capacity,
        int learnerCount,
        bool withPrerequisite = false)
    {
        await using var database = CreateDatabase();
        var targetCourse = new Course { Code = $"TARGET-{Guid.NewGuid():N}", Title = "Target course" };
        var prerequisite = new Course { Code = $"PRE-{Guid.NewGuid():N}", Title = "Prerequisite" };
        database.Courses.Add(targetCourse);
        if (withPrerequisite)
        {
            database.Courses.Add(prerequisite);
            await database.SaveChangesAsync();
            database.CoursePrerequisites.Add(new CoursePrerequisite
            {
                CourseId = targetCourse.Id,
                PrerequisiteCourseId = prerequisite.Id
            });
        }

        var learners = Enumerable.Range(0, learnerCount)
            .Select(index => new Learner { Name = $"Learner {index}" })
            .ToArray();
        database.Learners.AddRange(learners);
        var offering = new CourseOffering { Course = targetCourse, Capacity = capacity };
        database.CourseOfferings.Add(offering);
        await database.SaveChangesAsync();

        return new Scenario(
            offering.Id,
            learners.Select(learner => learner.Id).ToArray(),
            prerequisite.Id);
    }

    private async Task AddPrerequisiteCompletionAsync(int[] learnerIds, int prerequisiteCourseId)
    {
        await using var database = CreateDatabase();
        database.CourseCompletions.AddRange(learnerIds.Select(learnerId =>
            new LearnerCourseCompletion
            {
                LearnerId = learnerId,
                CourseId = prerequisiteCourseId,
                CompletedAtUtc = DateTime.UtcNow
            }));
        await database.SaveChangesAsync();
    }

    private sealed record Scenario(int OfferingId, int[] LearnerIds, int PrerequisiteCourseId);
}
