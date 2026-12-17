using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.ViewModels.Admin;

namespace StudySpot.Services;

public class AdminDashboardService : IAdminDashboardService
{
    private readonly StudySpotDbContext context;

    public AdminDashboardService(StudySpotDbContext context)
    {
        this.context = context;
    }

    public async Task<AdminDashboardViewModel> GetAsync()
    {
        // Every place has a type, so the types also give the number of public places.
        var placeTypes = await context.PlaceTypes
            .OrderBy(t => t.Name)
            .Select(t => new PlaceTypeCountViewModel
            {
                Name = t.Name,
                PublicPlacesCount = t.StudyPlaces.Count(p => p.IsPublic)
            })
            .ToListAsync();

        return new AdminDashboardViewModel
        {
            UsersCount = await context.Users.CountAsync(),
            PrivatePlacesCount = await context.StudyPlaces.CountAsync(p => !p.IsPublic),
            SessionsCount = await context.StudySessions.CountAsync(),
            ReviewsCount = await context.Reviews.CountAsync(),
            ReportedReviewsCount = await context.ReviewReports
                .Where(r => r.Review.StudyPlace.IsPublic)
                .Select(r => r.ReviewId)
                .Distinct()
                .CountAsync(),
            FavoritesCount = await context.Favorites.CountAsync(),
            StudyGoalsCount = await context.StudyGoals.CountAsync(),
            PlaceTypes = placeTypes
        };
    }
}
