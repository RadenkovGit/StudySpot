namespace StudySpot.Services;

public enum ReviewModerationResult
{
    Success,
    // The review does not exist or has no reports any more.
    NotFound,
    // The review or its reports are not what the administrator has seen.
    Changed
}
