using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.Admin;
using StudySpot.ViewModels.Pagination;
using static StudySpot.Common.PaginationConstants;

namespace StudySpot.Services;

public class PlaceTypeService : IPlaceTypeService
{
    private readonly StudySpotDbContext context;

    public PlaceTypeService(StudySpotDbContext context)
    {
        this.context = context;
    }

    public async Task<PagedResult<PlaceTypeListItemViewModel>> GetPageAsync(int page)
    {
        var pagination = new PaginationViewModel(page, PageSize, await context.PlaceTypes.CountAsync());

        var placeTypes = await context.PlaceTypes
            .AsNoTracking()
            .OrderBy(t => t.Name)
            .ThenBy(t => t.Id)
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .Select(t => new PlaceTypeListItemViewModel
            {
                Id = t.Id,
                Name = t.Name,
                PlacesCount = t.StudyPlaces.Count
            })
            .ToListAsync();

        return new PagedResult<PlaceTypeListItemViewModel>(placeTypes, pagination);
    }

    public async Task<PlaceTypeFormViewModel?> GetForEditAsync(int id)
    {
        return await context.PlaceTypes
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new PlaceTypeFormViewModel { Name = t.Name })
            .FirstOrDefaultAsync();
    }

    public async Task<PlaceTypeChangeResult> CreateAsync(PlaceTypeFormViewModel model)
    {
        if (await IsNameTakenAsync(model.Name))
        {
            return PlaceTypeChangeResult.DuplicateName;
        }

        var placeType = new PlaceType { Name = model.Name };
        context.PlaceTypes.Add(placeType);

        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            context.Entry(placeType).State = EntityState.Detached;

            // Another request can add the same name after the check above. The unique index then
            // refuses this one. Any other failure is not expected and is not hidden.
            if (await IsNameTakenAsync(model.Name))
            {
                return PlaceTypeChangeResult.DuplicateName;
            }

            throw;
        }

        return PlaceTypeChangeResult.Success;
    }

    public async Task<PlaceTypeChangeResult> UpdateAsync(int id, PlaceTypeFormViewModel model)
    {
        if (await IsNameTakenAsync(model.Name, id))
        {
            return PlaceTypeChangeResult.DuplicateName;
        }

        try
        {
            // Only the name changes, so the places of the type stay connected to it.
            var updatedRows = await context.PlaceTypes
                .Where(t => t.Id == id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.Name, model.Name));

            return updatedRows > 0 ? PlaceTypeChangeResult.Success : PlaceTypeChangeResult.NotFound;
        }
        catch (DbException)
        {
            // The same race as in CreateAsync.
            if (await IsNameTakenAsync(model.Name, id))
            {
                return PlaceTypeChangeResult.DuplicateName;
            }

            throw;
        }
    }

    public async Task<PlaceTypeDeleteViewModel?> GetForDeleteAsync(int id)
    {
        return await context.PlaceTypes
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new PlaceTypeDeleteViewModel
            {
                Id = t.Id,
                Name = t.Name,
                PlacesCount = t.StudyPlaces.Count,
                IsLastType = !context.PlaceTypes.Any(other => other.Id != t.Id)
            })
            .FirstOrDefaultAsync();
    }

    public async Task<PlaceTypeChangeResult> DeleteAsync(int id)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();

        // An update without a real change locks all types until the end. Two deletions cannot both
        // see another type left, and no place of this type can be saved in the meantime.
        await context.PlaceTypes.ExecuteUpdateAsync(setters => setters.SetProperty(t => t.Name, t => t.Name));

        var placeType = await GetForDeleteAsync(id);

        if (placeType == null)
        {
            return PlaceTypeChangeResult.NotFound;
        }

        if (placeType.PlacesCount > 0)
        {
            return PlaceTypeChangeResult.InUse;
        }

        if (placeType.IsLastType)
        {
            return PlaceTypeChangeResult.LastType;
        }

        await context.PlaceTypes.Where(t => t.Id == id).ExecuteDeleteAsync();
        await transaction.CommitAsync();

        return PlaceTypeChangeResult.Success;
    }

    // The database compares by its own rules: SQL Server ignores the letter casing, SQLite does not.
    // The names are compared here too, so both give the same answer.
    private async Task<bool> IsNameTakenAsync(string name, int ownId = 0)
    {
        var others = context.PlaceTypes.Where(t => t.Id != ownId);

        if (await others.AnyAsync(t => t.Name == name))
        {
            return true;
        }

        var names = await others.Select(t => t.Name).ToListAsync();

        return names.Any(other => string.Equals(other.Trim(), name, StringComparison.OrdinalIgnoreCase));
    }
}
