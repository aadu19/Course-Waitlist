using CharlesSchwabAI.Api.Models;
using CharlesSchwabAI.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace CharlesSchwabAI.Api.Controllers;

[ApiController]
[Route("api/offerings/{offeringId:int}")]
public sealed class EnrollmentsController(IEnrollmentService enrollments) : ControllerBase
{
    [HttpPost("enrollments")]
    public async Task<ActionResult<EnrollmentResult>> Enroll(
        int offeringId,
        EnrollLearnerRequest request,
        CancellationToken cancellationToken)
    {
        var result = await enrollments.EnrollAsync(
            offeringId,
            request.LearnerId,
            cancellationToken);
        return Ok(result);
    }

    [HttpDelete("enrollments/{learnerId:int}")]
    public async Task<ActionResult<DropResult>> Drop(
        int offeringId,
        int learnerId,
        CancellationToken cancellationToken)
    {
        var result = await enrollments.DropAsync(offeringId, learnerId, cancellationToken);
        return Ok(result);
    }

    [HttpGet("waitlist")]
    public async Task<ActionResult<IReadOnlyList<WaitlistLearnerResponse>>> GetWaitlist(
        int offeringId,
        CancellationToken cancellationToken)
    {
        var waitlist = await enrollments.GetWaitlistAsync(offeringId, cancellationToken);
        return Ok(waitlist.Select((item, index) =>
            new WaitlistLearnerResponse(index + 1, item.LearnerId, item.LearnerName)).ToArray());
    }
}
