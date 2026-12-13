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

        builder.Entity<PlaceType>().HasData(SeedData.PlaceTypes);
        builder.Entity<StudyPlace>().HasData(SeedData.StudyPlaces);
    }
}
