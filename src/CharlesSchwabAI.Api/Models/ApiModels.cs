using System.ComponentModel.DataAnnotations;

namespace CharlesSchwabAI.Api.Models;

public sealed class CreateLearnerRequest
{
    [Required, StringLength(100, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;
}

public sealed class CreateCourseRequest
{
    [Required, StringLength(32, MinimumLength = 1)]
    public string Code { get; init; } = string.Empty;

    [Required, StringLength(200, MinimumLength = 1)]
    public string Title { get; init; } = string.Empty;
}

public sealed class CreateOfferingRequest
{
    [Range(1, int.MaxValue)]
    public int CourseId { get; init; }

    [Range(1, int.MaxValue)]
    public int Capacity { get; init; }
}

public sealed class EnrollLearnerRequest
{
    [Range(1, int.MaxValue)]
    public int LearnerId { get; init; }
}

public sealed record LearnerResponse(int Id, string Name);

public sealed record CourseResponse(int Id, string Code, string Title, IReadOnlyList<int> PrerequisiteCourseIds);

public sealed record OfferingResponse(int Id, int CourseId, int Capacity, int EnrolledCount, int WaitlistCount);

public sealed record WaitlistLearnerResponse(int Position, int LearnerId, string Name);
