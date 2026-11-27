using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CharlesSchwabAI.Api.Domain;
using CharlesSchwabAI.Api.Models;
using CharlesSchwabAI.Api.Services;
using Microsoft.Data.Sqlite;

namespace CharlesSchwabAI.Tests;

public sealed class EnrollmentApiTests
{
    [Fact]
    public async Task SwaggerUiAndOpenApiDocumentAreAvailableInTesting()
    {
        using var factory = new EnrollmentApiFactory();
        using var client = factory.CreateClient();

        var uiResponse = await client.GetAsync("/swagger/index.html");
        var documentResponse = await client.GetAsync("/swagger/v1/swagger.json");
        using var document = JsonDocument.Parse(
            await documentResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, uiResponse.StatusCode);
        Assert.True(documentResponse.IsSuccessStatusCode);
        Assert.True(document.RootElement
            .GetProperty("paths")
            .TryGetProperty("/api/offerings/{offeringId}/enrollments", out _));
    }

    [Fact]
    public async Task InvalidCapacityReturnsBadRequest()
    {
        using var factory = new EnrollmentApiFactory();
        using var client = factory.CreateClient();
        var courseId = await CreateCourseAsync(client, "CAP", "Capacity course");

        var response = await client.PostAsJsonAsync(
            "/api/offerings",
            new CreateOfferingRequest { CourseId = courseId, Capacity = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PositiveCapacityAboveTenThousandIsAccepted()
    {
        using var factory = new EnrollmentApiFactory();
        using var client = factory.CreateClient();
        var courseId = await CreateCourseAsync(client, "LARGE", "Large course");

        var response = await client.PostAsJsonAsync(
            "/api/offerings",
            new CreateOfferingRequest { CourseId = courseId, Capacity = 10_001 });
        var offering = await response.Content.ReadFromJsonAsync<OfferingResponse>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(10_001, Assert.IsType<OfferingResponse>(offering).Capacity);
    }

    [Fact]
    public async Task SqliteWriterContentionReturnsServiceUnavailable()
    {
        using var factory = new EnrollmentApiFactory();
        using var client = factory.CreateClient();
        var courseId = await CreateCourseAsync(client, "BUSY", "Busy course");
        var learnerId = await CreateLearnerAsync(client, "Busy learner");
        var offeringId = await CreateOfferingAsync(client, courseId, capacity: 1);
        await using var lockConnection = new SqliteConnection(factory.ConnectionString);
        await lockConnection.OpenAsync();
        await using var writeLock = await lockConnection.BeginTransactionAsync();

        var response = await client.PostAsJsonAsync(
            $"/api/offerings/{offeringId}/enrollments",
            new EnrollLearnerRequest { LearnerId = learnerId });
        var responseBody = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("database_busy", responseBody);
        Assert.Equal("1", response.Headers.RetryAfter?.Delta?.TotalSeconds.ToString("0"));
    }

    [Fact]
    public async Task DuplicateEnrollmentAndRepeatedDropMapToExpectedStatuses()
    {
        using var factory = new EnrollmentApiFactory();
        using var client = factory.CreateClient();
        var courseId = await CreateCourseAsync(client, "DUP", "Duplicate course");
        var learnerId = await CreateLearnerAsync(client, "Duplicate learner");
        var offeringId = await CreateOfferingAsync(client, courseId, capacity: 1);
        var request = new EnrollLearnerRequest { LearnerId = learnerId };

        var enrolled = await client.PostAsJsonAsync(
            $"/api/offerings/{offeringId}/enrollments",
            request);
        var duplicate = await client.PostAsJsonAsync(
            $"/api/offerings/{offeringId}/enrollments",
            request);
        var dropped = await client.DeleteAsync(
            $"/api/offerings/{offeringId}/enrollments/{learnerId}");
        var repeatedDrop = await client.DeleteAsync(
            $"/api/offerings/{offeringId}/enrollments/{learnerId}");
        var missingOffering = await client.PostAsJsonAsync(
            "/api/offerings/999999/enrollments",
            request);
        var missingLearner = await client.PostAsJsonAsync(
            $"/api/offerings/{offeringId}/enrollments",
            new EnrollLearnerRequest { LearnerId = 999999 });
        var enrollmentResult = await enrolled.Content.ReadFromJsonAsync<EnrollmentResult>();

        Assert.Equal(HttpStatusCode.OK, enrolled.StatusCode);
        Assert.Equal(RegistrationStatus.Enrolled, Assert.IsType<EnrollmentResult>(enrollmentResult).Status);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, dropped.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, repeatedDrop.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingOffering.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingLearner.StatusCode);
    }

    [Fact]
    public async Task UnmetPrerequisitesReturnUnprocessableEntity()
    {
        using var factory = new EnrollmentApiFactory();
        using var client = factory.CreateClient();
        var prerequisiteId = await CreateCourseAsync(client, "PRE", "Prerequisite");
        var courseId = await CreateCourseAsync(client, "ADV", "Advanced course");
        var prerequisiteResponse = await client.PostAsync(
            $"/api/courses/{courseId}/prerequisites/{prerequisiteId}",
            content: null);
        var learnerId = await CreateLearnerAsync(client, "Ineligible learner");
        var offeringId = await CreateOfferingAsync(client, courseId, capacity: 1);

        var enrollment = await client.PostAsJsonAsync(
            $"/api/offerings/{offeringId}/enrollments",
            new EnrollLearnerRequest { LearnerId = learnerId });

        Assert.Equal(HttpStatusCode.NoContent, prerequisiteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, enrollment.StatusCode);
    }

    private static async Task<int> CreateCourseAsync(
        HttpClient client,
        string code,
        string title)
    {
        var response = await client.PostAsJsonAsync(
            "/api/courses",
            new CreateCourseRequest { Code = code, Title = title });
        response.EnsureSuccessStatusCode();
        var course = await response.Content.ReadFromJsonAsync<CourseResponse>();
        return Assert.IsType<CourseResponse>(course).Id;
    }

    private static async Task<int> CreateLearnerAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync(
            "/api/learners",
            new CreateLearnerRequest { Name = name });
        response.EnsureSuccessStatusCode();
        var learner = await response.Content.ReadFromJsonAsync<LearnerResponse>();
        return Assert.IsType<LearnerResponse>(learner).Id;
    }

    private static async Task<int> CreateOfferingAsync(
        HttpClient client,
        int courseId,
        int capacity)
    {
        var response = await client.PostAsJsonAsync(
            "/api/offerings",
            new CreateOfferingRequest { CourseId = courseId, Capacity = capacity });
        response.EnsureSuccessStatusCode();
        var offering = await response.Content.ReadFromJsonAsync<OfferingResponse>();
        return Assert.IsType<OfferingResponse>(offering).Id;
    }
}
