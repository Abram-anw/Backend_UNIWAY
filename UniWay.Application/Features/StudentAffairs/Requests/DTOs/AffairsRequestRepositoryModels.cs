namespace UniWay.Application.Features.StudentAffairs.Requests.DTOs;

public enum AffairsRequestListScope
{
    /// <summary>Available unclaimed Pending requests plus requests claimed by the current employee.</summary>
    Operational,

    /// <summary>Unclaimed Pending requests (AffairsUserID IS NULL) visible to all Affairs employees.</summary>
    AvailableOnly,

    /// <summary>Pending requests claimed by the current employee.</summary>
    MyAssignedPending,

    /// <summary>Completed (Approved or Rejected) requests assigned to the current employee.</summary>
    MyCompleted
}

public sealed record AffairsRequestQueryFilter(
    AffairsRequestListScope Scope,
    string? NormalizedStatus,
    string? SearchTerm);

public sealed record CreateStudentRequestCommand(
    string RequestId,
    string FacultyStudentUserId,
    string TrackingCode,
    string TypeName,
    string? Details,
    decimal? Price,
    DateTime CreatedAtUtc);

public enum StudentRequestSubmissionStatus
{
    Succeeded,
    StudentProfileNotFound,
    DuplicateTrackingCode
}

public sealed record StudentRequestSubmissionResult(
    StudentRequestSubmissionStatus Status);

public enum AffairsRequestAccessOutcome
{
    Found,
    RequestNotFound,
    MissingReviewRelationship,
    NotAssignedEmployee,
    InvalidUnclaimedState
}

public sealed record AffairsRequestDetailLookupResult(
    AffairsRequestAccessOutcome Outcome,
    AffairsRequestDetailDto? Request = null);

public enum AffairsRequestClaimStatus
{
    Succeeded,
    RequestNotFound,
    MissingReviewRelationship,
    AlreadyClaimed,
    InvalidStatusTransition
}

public sealed record AffairsRequestClaimResult(
    AffairsRequestClaimStatus Status);

public enum AffairsRequestDecisionStatus
{
    Succeeded,
    RequestNotFound,
    MissingReviewRelationship,
    NotClaimed,
    NotAssignedEmployee,
    InvalidStatusTransition
}

public sealed record AffairsRequestDecisionResult(
    AffairsRequestDecisionStatus Status);
