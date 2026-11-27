namespace CharlesSchwabAI.Api.Services;

public interface IEnrollmentService
{
    Task<EnrollmentResult> EnrollAsync(
        int offeringId,
        int learnerId,
        CancellationToken cancellationToken);

    Task<DropResult> DropAsync(
        int offeringId,
        int learnerId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<(int LearnerId, string LearnerName)>> GetWaitlistAsync(
        int offeringId,
        CancellationToken cancellationToken);
}
