using StudySpot.Data.Entities;

namespace StudySpot.Data;

// EF Core compares with C# rules, so "OwnerId == userId" alone would match ownerless records
// when there is no user. The null checks keep those records hidden from everyone.
public static class OwnershipExtensions
{
    public static IQueryable<StudyPlace> VisibleTo(this IQueryable<StudyPlace> places, string? userId)
        => places.Where(p => p.IsPublic || (p.OwnerId != null && p.OwnerId == userId));

    public static IQueryable<StudyPlace> OwnedBy(this IQueryable<StudyPlace> places, string userId)
        => places.Where(p => p.OwnerId != null && p.OwnerId == userId);

    public static IQueryable<StudySession> OwnedBy(this IQueryable<StudySession> sessions, string userId)
        => sessions.Where(s => s.OwnerId != null && s.OwnerId == userId);

    public static IQueryable<StudyGoal> OwnedBy(this IQueryable<StudyGoal> goals, string userId)
        => goals.Where(g => g.UserId == userId);

    public static IQueryable<Review> OwnedBy(this IQueryable<Review> reviews, string userId)
        => reviews.Where(r => r.UserId == userId);
}
