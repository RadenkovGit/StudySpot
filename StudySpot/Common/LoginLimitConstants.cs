namespace StudySpot.Common;

public static class LoginLimitConstants
{
    public const string RateLimitPolicy = "Login";

    // Login requests allowed from one address within one window.
    public const int RequestsPerWindow = 10;
    public const int WindowSeconds = 60;

    // Accounts share a fixed number of slots. A slot checks one password at a time and lets a few attempts wait.
    public const int AccountSlots = 64;
    public const int WaitingAttemptsPerSlot = 10;
}
