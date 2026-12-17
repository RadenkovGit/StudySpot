using Microsoft.AspNetCore.Identity;

namespace StudySpot.Data.Entities;

public class ApplicationUser : IdentityUser
{
    public ICollection<StudyPlace> StudyPlaces { get; set; } = new List<StudyPlace>();

    public ICollection<StudySession> StudySessions { get; set; } = new List<StudySession>();

    public ICollection<Favorite> Favorites { get; set; } = new List<Favorite>();

    public ICollection<Review> Reviews { get; set; } = new List<Review>();

    public ICollection<ReviewReport> ReviewReports { get; set; } = new List<ReviewReport>();

    public ICollection<StudyGoal> StudyGoals { get; set; } = new List<StudyGoal>();
}
