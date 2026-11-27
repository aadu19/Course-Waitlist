using CharlesSchwabAI.Api.Domain;
using CharlesSchwabAI.Api.Models;
using CharlesSchwabAI.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace CharlesSchwabAI.Api.Controllers;

[ApiController]
[Route("api")]
public sealed class CatalogController(CatalogService catalog) : ControllerBase
{
    [HttpPost("learners")]
    public async Task<ActionResult<LearnerResponse>> CreateLearner(
        CreateLearnerRequest request,
        CancellationToken cancellationToken)
    {
        var learner = await catalog.CreateLearnerAsync(request.Name, cancellationToken);
        var response = new LearnerResponse(learner.Id, learner.Name);
        return CreatedAtRoute(nameof(GetLearner), new { learnerId = learner.Id }, response);
    }

    [HttpGet("learners/{learnerId:int}", Name = nameof(GetLearner))]
    public async Task<ActionResult<LearnerResponse>> GetLearner(
        int learnerId,
        CancellationToken cancellationToken)
    {
        var learner = await catalog.GetLearnerAsync(learnerId, cancellationToken);
        return learner is null
            ? NotFound()
            : Ok(new LearnerResponse(learner.Id, learner.Name));
    }

    [HttpPost("courses")]
    public async Task<ActionResult<CourseResponse>> CreateCourse(
        CreateCourseRequest request,
        CancellationToken cancellationToken)
    {
        var course = await catalog.CreateCourseAsync(request.Code, request.Title, cancellationToken);
        var response = new CourseResponse(course.Id, course.Code, course.Title, []);
        return CreatedAtRoute(nameof(GetCourse), new { courseId = course.Id }, response);
    }

    [HttpGet("courses/{courseId:int}", Name = nameof(GetCourse))]
    public async Task<ActionResult<CourseResponse>> GetCourse(
        int courseId,
        CancellationToken cancellationToken)
    {
        var course = await catalog.GetCourseAsync(courseId, cancellationToken);
        return course is null
            ? NotFound()
            : Ok(new CourseResponse(
                course.Id,
                course.Code,
                course.Title,
                course.Prerequisites.Select(item => item.PrerequisiteCourseId).ToArray()));
    }

    [HttpPost("courses/{courseId:int}/prerequisites/{prerequisiteCourseId:int}")]
    public async Task<IActionResult> AddPrerequisite(
        int courseId,
        int prerequisiteCourseId,
        CancellationToken cancellationToken)
    {
        await catalog.AddPrerequisiteAsync(courseId, prerequisiteCourseId, cancellationToken);
        return NoContent();
    }

    [HttpPost("learners/{learnerId:int}/completed-courses/{courseId:int}")]
    public async Task<IActionResult> RecordCompletion(
        int learnerId,
        int courseId,
        CancellationToken cancellationToken)
    {
        await catalog.RecordCompletionAsync(learnerId, courseId, cancellationToken);
        return NoContent();
    }

    [HttpPost("offerings")]
    public async Task<ActionResult<OfferingResponse>> CreateOffering(
        CreateOfferingRequest request,
        CancellationToken cancellationToken)
    {
        var offering = await catalog.CreateOfferingAsync(
            request.CourseId,
            request.Capacity,
            cancellationToken);
        var response = new OfferingResponse(offering.Id, offering.CourseId, offering.Capacity, 0, 0);
        return CreatedAtRoute(nameof(GetOffering), new { offeringId = offering.Id }, response);
    }

    [HttpGet("offerings/{offeringId:int}", Name = nameof(GetOffering))]
    public async Task<ActionResult<OfferingResponse>> GetOffering(
        int offeringId,
        CancellationToken cancellationToken)
    {
        var offering = await catalog.GetOfferingAsync(offeringId, cancellationToken);
        if (offering is null)
        {
            return NotFound();
        }

        var enrolledCount = offering.Registrations.Count(item =>
            item.Status == RegistrationStatus.Enrolled);
        var waitlistCount = offering.Registrations.Count(item =>
            item.Status == RegistrationStatus.Waitlisted);
        return Ok(new OfferingResponse(
            offering.Id,
            offering.CourseId,
            offering.Capacity,
            enrolledCount,
            waitlistCount));
    }
}
