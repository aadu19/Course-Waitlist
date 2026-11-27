using System.Text.Json.Serialization;

namespace CharlesSchwabAI.Api.Domain;

public sealed class Learner
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public ICollection<LearnerCourseCompletion> CompletedCourses { get; set; } = [];
}

public sealed class Course
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Title { get; set; }
    public ICollection<CoursePrerequisite> Prerequisites { get; set; } = [];
}

public sealed class CoursePrerequisite
{
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int PrerequisiteCourseId { get; set; }
}

public sealed class LearnerCourseCompletion
{
    public int LearnerId { get; set; }
    public Learner Learner { get; set; } = null!;
    public int CourseId { get; set; }
    public DateTime CompletedAtUtc { get; set; }
}

public sealed class CourseOffering
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int Capacity { get; set; }
    public ICollection<CourseRegistration> Registrations { get; set; } = [];
}

public sealed class CourseRegistration
{
    public int Id { get; set; }
    public int OfferingId { get; set; }
    public CourseOffering Offering { get; set; } = null!;
    public int LearnerId { get; set; }
    public Learner Learner { get; set; } = null!;
    public RegistrationStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RegistrationStatus
{
    Enrolled,
    Waitlisted
}
