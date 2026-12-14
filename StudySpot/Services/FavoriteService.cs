using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudyPlaces;
using static StudySpot.Common.PaginationConstants;

namespace StudySpot.Services;

public class FavoriteService : IFavoriteService
{
    private readonly StudySpotDbContext context;

    public FavoriteService(StudySpotDbContext context)
    {
        this.context = context;
    }

    public async Task<bool> AddAsync(int placeId, string userId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        await using var transaction = await context.Database.BeginTransactionAsync();

        // An update without a real change locks the place. Until the end it cannot be hidden or deleted,
        // and another request cannot add the same favorite.
        var lockedRows = await context.StudyPlaces
            .VisibleTo(userId)
            .Where(p => p.Id == placeId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.IsPublic, p => p.IsPublic));

        if (lockedRows == 0)
        {
            return false;
        }

        if (!await IsFavoriteAsync(placeId, userId))
        {
            context.Favorites.Add(new Favorite { UserId = userId, StudyPlaceId = placeId, CreatedOnUtc = DateTime.UtcNow });
            await context.SaveChangesAsync();
        }

        await transaction.CommitAsync();

        return true;
    }

    public async Task RemoveAsync(int placeId, string userId)
    {
        await context.Favorites
            .Where(f => f.UserId == userId && f.StudyPlaceId == placeId)
            .ExecuteDeleteAsync();
    }

    public async Task<bool> IsFavoriteAsync(int placeId, string userId)
    {
        return await context.Favorites.AnyAsync(f => f.UserId == userId && f.StudyPlaceId == placeId);
    }

    public async Task<PagedResult<StudyPlaceListItemViewModel>> GetPageAsync(string userId, int page)
    {
        var query = context.StudyPlaces
            .AsNoTracking()
            .VisibleTo(userId)
            .SelectMany(p => p.Favorites)
            .Where(f => f.UserId == userId);

        var pagination = new PaginationViewModel(page, PageSize, await query.CountAsync());

        var places = await query
            .OrderByDescending(f => f.CreatedOnUtc)
            .ThenByDescending(f => f.StudyPlaceId)
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .Select(f => new StudyPlaceListItemViewModel
            {
                Id = f.StudyPlaceId,
                Name = f.StudyPlace.Name,
                Location = f.StudyPlace.Location,
                PlaceTypeName = f.StudyPlace.PlaceType.Name,
                HasWifi = f.StudyPlace.HasWifi,
                HasPowerOutlets = f.StudyPlace.HasPowerOutlets,
                IsPublic = f.StudyPlace.IsPublic
            })
            .ToListAsync();

        return new PagedResult<StudyPlaceListItemViewModel>(places, pagination);
    }
}
