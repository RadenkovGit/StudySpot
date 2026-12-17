using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudyPlaces;
using static StudySpot.Common.PaginationConstants;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.Services;

public class StudyPlaceService : IStudyPlaceService
{
    private readonly StudySpotDbContext context;

    public StudyPlaceService(StudySpotDbContext context)
    {
        this.context = context;
    }

    public async Task<PagedResult<StudyPlaceListItemViewModel>> GetPageAsync(StudyPlaceFilter filter, string? userId, int page)
    {
        // The visibility rules come first, so no filter or sort order can bring back a hidden place.
        var query = context.StudyPlaces.AsNoTracking().VisibleTo(userId);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();

            // No name or location is this long, and a longer term would exceed the SQL parameter size.
            if (term.Length > Math.Max(PlaceNameMaxLength, PlaceLocationMaxLength))
            {
                return new PagedResult<StudyPlaceListItemViewModel>(
                    new List<StudyPlaceListItemViewModel>(),
                    new PaginationViewModel(page, PageSize, 0));
            }

            query = query.Where(p => p.Name.Contains(term) || p.Location.Contains(term));
        }

        if (filter.PlaceTypeId.HasValue)
        {
            query = query.Where(p => p.PlaceTypeId == filter.PlaceTypeId.Value);
        }

        if (filter.HasWifi)
        {
            query = query.Where(p => p.HasWifi);
        }

        if (filter.HasPowerOutlets)
        {
            query = query.Where(p => p.HasPowerOutlets);
        }

        // A place without reviews has no average, so the comparison is never true for it.
        if (filter.MinRating.HasValue)
        {
            var minRating = filter.MinRating.Value;
            query = query.Where(p => p.Reviews.Average(r => (double?)r.Rating) >= minRating);
        }

        // An anonymous visitor has neither places nor favorites, and the user always comes from the sign-in.
        if (userId != null && filter.MineOnly)
        {
            query = query.OwnedBy(userId);
        }

        if (userId != null && filter.FavoritesOnly)
        {
            query = query.Where(p => p.Favorites.Any(f => f.UserId == userId));
        }

        // Counted after the visibility rules and the filters, so hidden places are never included.
        var pagination = new PaginationViewModel(page, PageSize, await query.CountAsync());

        var places = await Sort(query, filter.Sort)
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .Select(p => new StudyPlaceListItemViewModel
            {
                Id = p.Id,
                Name = p.Name,
                Location = p.Location,
                PlaceTypeName = p.PlaceType.Name,
                HasWifi = p.HasWifi,
                HasPowerOutlets = p.HasPowerOutlets,
                IsPublic = p.IsPublic,
                ReviewsCount = p.Reviews.Count,
                AverageRating = p.Reviews.Average(r => (double?)r.Rating)
            })
            .ToListAsync();

        return new PagedResult<StudyPlaceListItemViewModel>(places, pagination);
    }

    // The name and the id come last in every order, so places with equal values never change position between pages.
    // A place without reviews has no average. The databases put such a value last in a descending order.
    private static IOrderedQueryable<StudyPlace> Sort(IQueryable<StudyPlace> query, PlaceSort sort) => sort switch
    {
        PlaceSort.NameDescending => query.OrderByDescending(p => p.Name).ThenBy(p => p.Id),
        PlaceSort.HighestRated => query
            .OrderByDescending(p => p.Reviews.Average(r => (double?)r.Rating))
            .ThenByDescending(p => p.Reviews.Count)
            .ThenBy(p => p.Name)
            .ThenBy(p => p.Id),
        PlaceSort.MostReviewed => query
            .OrderByDescending(p => p.Reviews.Count)
            .ThenBy(p => p.Name)
            .ThenBy(p => p.Id),
        _ => query.OrderBy(p => p.Name).ThenBy(p => p.Id)
    };

    public async Task<StudyPlaceDetailsViewModel?> GetDetailsAsync(int id, string? userId)
    {
        return await context.StudyPlaces
            .AsNoTracking()
            .VisibleTo(userId)
            .Where(p => p.Id == id)
            .Select(p => new StudyPlaceDetailsViewModel
            {
                Id = p.Id,
                Name = p.Name,
                Location = p.Location,
                Notes = p.Notes,
                PlaceTypeName = p.PlaceType.Name,
                HasWifi = p.HasWifi,
                HasPowerOutlets = p.HasPowerOutlets,
                IsPublic = p.IsPublic,
                IsOwner = p.OwnerId != null && p.OwnerId == userId,
                SessionsCount = p.StudySessions.Count(s => s.OwnerId != null && s.OwnerId == userId),
                TotalMinutes = p.StudySessions
                    .Where(s => s.OwnerId != null && s.OwnerId == userId)
                    .Sum(s => s.DurationMinutes)
            })
            .FirstOrDefaultAsync();
    }

    public async Task<IReadOnlyList<PlaceTypeOptionViewModel>> GetPlaceTypesAsync()
    {
        return await context.PlaceTypes
            .AsNoTracking()
            .OrderBy(t => t.Id)
            .Select(t => new PlaceTypeOptionViewModel { Id = t.Id, Name = t.Name })
            .ToListAsync();
    }

    public async Task<bool> PlaceTypeExistsAsync(int placeTypeId)
    {
        return await context.PlaceTypes.AnyAsync(t => t.Id == placeTypeId);
    }

    // A null means that the place type no longer exists, so nothing was saved.
    public async Task<int?> CreateAsync(StudyPlaceFormViewModel model, string userId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        await using var transaction = await context.Database.BeginTransactionAsync();

        if (!await LockPlaceTypeAsync(model.PlaceTypeId!.Value))
        {
            return null;
        }

        var place = new StudyPlace
        {
            Name = model.Name,
            Location = model.Location,
            Notes = model.Notes,
            HasWifi = model.HasWifi,
            HasPowerOutlets = model.HasPowerOutlets,
            PlaceTypeId = model.PlaceTypeId!.Value,
            IsPublic = model.IsPublic,
            OwnerId = userId
        };

        context.StudyPlaces.Add(place);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();

        return place.Id;
    }

    public async Task<bool> IsOwnerAsync(int id, string userId)
    {
        return await context.StudyPlaces.OwnedBy(userId).AnyAsync(p => p.Id == id);
    }

    public async Task<StudyPlaceEditViewModel?> GetForEditAsync(int id, string userId)
    {
        return await context.StudyPlaces
            .AsNoTracking()
            .OwnedBy(userId)
            .Where(p => p.Id == id)
            .Select(p => new StudyPlaceEditViewModel
            {
                Id = p.Id,
                Name = p.Name,
                Location = p.Location,
                Notes = p.Notes,
                HasWifi = p.HasWifi,
                HasPowerOutlets = p.HasPowerOutlets,
                PlaceTypeId = p.PlaceTypeId,
                IsPublic = p.IsPublic
            })
            .FirstOrDefaultAsync();
    }

    public async Task<StudyPlaceChangeResult> UpdateAsync(StudyPlaceEditViewModel model, string userId)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();

        // The type is always locked before a place, in the same order as when a place is added.
        if (!await LockPlaceTypeAsync(model.PlaceTypeId!.Value))
        {
            return StudyPlaceChangeResult.PlaceTypeNotFound;
        }

        // Then the update, which locks the place: no session can be recorded there until the end.
        var updatedRows = await context.StudyPlaces
            .OwnedBy(userId)
            .Where(p => p.Id == model.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Name, model.Name)
                .SetProperty(p => p.Location, model.Location)
                .SetProperty(p => p.Notes, model.Notes)
                .SetProperty(p => p.HasWifi, model.HasWifi)
                .SetProperty(p => p.HasPowerOutlets, model.HasPowerOutlets)
                .SetProperty(p => p.PlaceTypeId, model.PlaceTypeId!.Value)
                .SetProperty(p => p.IsPublic, model.IsPublic));

        if (updatedRows == 0)
        {
            return StudyPlaceChangeResult.NotFound;
        }

        if (!model.IsPublic)
        {
            // Leaving without a commit rolls the update back.
            if (await context.StudySessions
                .AnyAsync(s => s.StudyPlaceId == model.Id && s.OwnerId != null && s.OwnerId != userId))
            {
                return StudyPlaceChangeResult.UsedByOthers;
            }

            // The owner cannot review the place, so every review is someone else's.
            if (await context.Reviews.AnyAsync(r => r.StudyPlaceId == model.Id))
            {
                return StudyPlaceChangeResult.Reviewed;
            }

            // Others can no longer see a private place, so it leaves their favorites too.
            await context.Favorites
                .Where(f => f.StudyPlaceId == model.Id && f.UserId != userId)
                .ExecuteDeleteAsync();
        }

        await transaction.CommitAsync();

        return StudyPlaceChangeResult.Success;
    }

    public async Task<StudyPlaceDeleteViewModel?> GetForDeleteAsync(int id, string userId)
    {
        return await context.StudyPlaces
            .AsNoTracking()
            .OwnedBy(userId)
            .Where(p => p.Id == id)
            .Select(p => new StudyPlaceDeleteViewModel
            {
                Id = p.Id,
                Name = p.Name,
                Location = p.Location,
                PlaceTypeName = p.PlaceType.Name,
                SessionsCount = p.StudySessions.Count(s => s.OwnerId == userId),
                IsUsedByOthers = p.StudySessions.Any(s => s.OwnerId != userId),
                HasReviews = p.Reviews.Any()
            })
            .FirstOrDefaultAsync();
    }

    public async Task<StudyPlaceChangeResult> DeleteAsync(int id, string userId)
    {
        var place = context.StudyPlaces.OwnedBy(userId).Where(p => p.Id == id);

        await using var transaction = await context.Database.BeginTransactionAsync();

        // An update without a real change locks the place: no session can be recorded there until the end.
        var lockedRows = await place.ExecuteUpdateAsync(setters => setters.SetProperty(p => p.IsPublic, p => p.IsPublic));

        if (lockedRows == 0)
        {
            return StudyPlaceChangeResult.NotFound;
        }

        // Sessions without an owner count as someone else's too.
        if (await context.StudySessions.AnyAsync(s => s.StudyPlaceId == id && s.OwnerId != userId))
        {
            return StudyPlaceChangeResult.UsedByOthers;
        }

        if (await context.Reviews.AnyAsync(r => r.StudyPlaceId == id))
        {
            return StudyPlaceChangeResult.Reviewed;
        }

        await context.StudySessions.OwnedBy(userId).Where(s => s.StudyPlaceId == id).ExecuteDeleteAsync();
        // The favorites of the place are deleted with it by the database.
        await place.ExecuteDeleteAsync();
        await transaction.CommitAsync();

        return StudyPlaceChangeResult.Success;
    }

    // An update without a real change locks the type: it cannot be deleted until the place is saved.
    private async Task<bool> LockPlaceTypeAsync(int placeTypeId)
    {
        return await context.PlaceTypes
            .Where(t => t.Id == placeTypeId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.Name, t => t.Name)) > 0;
    }
}
