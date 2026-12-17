using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using StudySpot.Data.Entities;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.Data;

public class StudySpotDbContext : IdentityDbContext<ApplicationUser>
{
    public StudySpotDbContext(DbContextOptions<StudySpotDbContext> options)
        : base(options)
    {
    }

    public DbSet<PlaceType> PlaceTypes { get; set; } = null!;

    public DbSet<StudyPlace> StudyPlaces { get; set; } = null!;

    public DbSet<StudySession> StudySessions { get; set; } = null!;

    public DbSet<Favorite> Favorites { get; set; } = null!;

    public DbSet<Review> Reviews { get; set; } = null!;

    public DbSet<StudyGoal> StudyGoals { get; set; } = null!;

    public DbSet<ReviewReport> ReviewReports { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<PlaceType>()
            .HasIndex(t => t.Name)
            .IsUnique();

        builder.Entity<StudyPlace>(entity =>
        {
            entity.HasOne(p => p.PlaceType)
                .WithMany(t => t.StudyPlaces)
                .HasForeignKey(p => p.PlaceTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(p => p.Owner)
                .WithMany(u => u.StudyPlaces)
                .HasForeignKey(p => p.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudySession>(entity =>
        {
            // Never a cascade: a place can hold the sessions of several users.
            entity.HasOne(s => s.StudyPlace)
                .WithMany(p => p.StudySessions)
                .HasForeignKey(s => s.StudyPlaceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.Owner)
                .WithMany(u => u.StudySessions)
                .HasForeignKey(s => s.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_StudySessions_DurationMinutes",
                $"[DurationMinutes] BETWEEN {SessionMinDurationMinutes} AND {SessionMaxDurationMinutes}"));
        });

        builder.Entity<Favorite>(entity =>
        {
            // The key lets a user have a place among the favorites only once.
            entity.HasKey(f => new { f.UserId, f.StudyPlaceId });

            // A favorite is only a bookmark, so it goes away together with its place or user.
            entity.HasOne(f => f.StudyPlace)
                .WithMany(p => p.Favorites)
                .HasForeignKey(f => f.StudyPlaceId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(f => f.User)
                .WithMany(u => u.Favorites)
                .HasForeignKey(f => f.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // DATALENGTH counts two bytes for each character as .NET counts them, whatever the collation.
        // The SQLite database of the tests only has LENGTH.
        var commentLengthCheck = Database.IsSqlServer()
            ? $"DATALENGTH(TRIM([Comment])) >= {ReviewCommentMinLength * 2}"
            : $"LENGTH(TRIM([Comment])) >= {ReviewCommentMinLength}";

        builder.Entity<Review>(entity =>
        {
            entity.HasIndex(r => new { r.UserId, r.StudyPlaceId })
                .IsUnique();

            // Never a cascade: a review belongs to its author, not to the owner of the place.
            entity.HasOne(r => r.StudyPlace)
                .WithMany(p => p.Reviews)
                .HasForeignKey(r => r.StudyPlaceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.User)
                .WithMany(u => u.Reviews)
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Reviews_Rating", $"[Rating] BETWEEN {ReviewMinRating} AND {ReviewMaxRating}");

                t.HasCheckConstraint("CK_Reviews_Comment", commentLengthCheck);
            });
        });

        builder.Entity<ReviewReport>(entity =>
        {
            // One pending report of a user for each review.
            entity.HasIndex(r => new { r.ReporterId, r.ReviewId })
                .IsUnique();

            // A report is only a request about its review, so it goes away together with the review or the reporter.
            entity.HasOne(r => r.Review)
                .WithMany(r => r.Reports)
                .HasForeignKey(r => r.ReviewId)
                .OnDelete(DeleteBehavior.Cascade);

            // Reviews are never deleted together with their author, so this is no second cascade path.
            entity.HasOne(r => r.Reporter)
                .WithMany(u => u.ReviewReports)
                .HasForeignKey(r => r.ReporterId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_ReviewReports_Reason",
                $"[Reason] BETWEEN {(int)Enum.GetValues<ReviewReportReason>().Min()} AND {(int)Enum.GetValues<ReviewReportReason>().Max()}"));
        });

        // Both forms count the days since Monday 1 January 1900, whatever the language settings of the server.
        var mondayCheck = Database.IsSqlServer()
            ? "DATEDIFF(day, '19000101', [WeekStartDate]) % 7 = 0"
            : "CAST(julianday([WeekStartDate]) - julianday('1900-01-01') AS INTEGER) % 7 = 0";

        builder.Entity<StudyGoal>(entity =>
        {
            // One goal for each week.
            entity.HasIndex(g => new { g.UserId, g.WeekStartDate })
                .IsUnique();

            // A goal is only personal planning, so it goes away together with its user.
            entity.HasOne(g => g.User)
                .WithMany(u => u.StudyGoals)
                .HasForeignKey(g => g.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.ToTable(t =>
            {
                t.HasCheckConstraint(
                    "CK_StudyGoals_TargetMinutes",
                    $"[TargetMinutes] BETWEEN {StudyGoalMinTargetMinutes} AND {StudyGoalMaxTargetMinutes}");

                t.HasCheckConstraint("CK_StudyGoals_WeekStartDate", mondayCheck);
            });
        });

        builder.Entity<PlaceType>().HasData(SeedData.PlaceTypes);
        builder.Entity<StudyPlace>().HasData(SeedData.StudyPlaces);
    }
}
