using System.Data;
using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Common.PaginationConstants;

namespace StudySpot.Services;

public class StudySessionService : IStudySessionService
{
    private readonly StudySpotDbContext context;

    public StudySessionService(StudySpotDbContext context)
    {
        this.context = context;
    }

    public async Task<IReadOnlyList<PlaceOptionViewModel>> GetPlaceOptionsAsync(string userId)
    {
        return await context.StudyPlaces
            .AsNoTracking()
            .VisibleTo(userId)
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Select(p => new PlaceOptionViewModel { Id = p.Id, Name = p.Name })
            .ToListAsync();
    }

    public async Task<bool> PlaceExistsAsync(int placeId, string userId)
    {
        return await context.StudyPlaces.VisibleTo(userId).AnyAsync(p => p.Id == placeId);
    }

    public async Task<bool> CreateAsync(StudySessionFormViewModel model, string userId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        // Repeatable read keeps the place from being hidden or deleted between the check and the insert.
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);

        if (!await PlaceExistsAsync(model.StudyPlaceId!.Value, userId))
        {
            return false;
        }

        var session = new StudySession
        {
            StudyPlaceId = model.StudyPlaceId.Value,
            OwnerId = userId,
            Date = model.Date!.Value,
            DurationMinutes = model.DurationMinutes!.Value,
            Notes = model.Notes
        };

        context.StudySessions.Add(session);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();

        return true;
    }

    public async Task<string?> GetPlaceNameAsync(int placeId, string userId)
    {
        return await context.StudyPlaces
            .AsNoTracking()
            .VisibleTo(userId)
            .Where(p => p.Id == placeId)
            .Select(p => p.Name)
            .FirstOrDefaultAsync();
    }

    public async Task<StudySessionHistoryViewModel> GetHistoryAsync(StudySessionFilter filter, string userId, int page)
    {
        // The owner comes first, so neither the filters nor the totals can reach the sessions of others.
        var query = context.StudySessions.AsNoTracking().OwnedBy(userId);

        if (filter.PlaceId.HasValue)
        {
            query = query.Where(s => s.StudyPlaceId == filter.PlaceId.Value);
        }

        if (filter.From.HasValue)
        {
            query = query.Where(s => s.Date >= filter.From.Value);
        }

        if (filter.To.HasValue)
        {
            query = query.Where(s => s.Date <= filter.To.Value);
        }

        // One query for the count and the total of all matching sessions, not only the ones on this page.
        var totals = await query
            .GroupBy(s => 1)
            .Select(g => new { Count = g.Count(), Minutes = g.Sum(s => (long)s.DurationMinutes) })
            .FirstOrDefaultAsync();

        var totalSessions = totals?.Count ?? 0;
        var pagination = new PaginationViewModel(page, PageSize, totalSessions);

        var sessions = await Sort(query, filter.Sort)
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .Select(s => new StudySessionListItemViewModel
            {
                Id = s.Id,
                StudyPlaceId = s.StudyPlaceId,
                PlaceName = s.StudyPlace.Name,
                Date = s.Date,
                DurationMinutes = s.DurationMinutes,
                Notes = s.Notes
            })
            .ToListAsync();

        // Without matches it is only worth asking whether the filters or the user's history is empty.
        var hasSessions = totalSessions > 0
            || (filter.HasFilters && await context.StudySessions.OwnedBy(userId).AnyAsync());

        return new StudySessionHistoryViewModel
        {
            Filter = filter,
            Sessions = sessions,
            Pagination = pagination,
            TotalSessions = totalSessions,
            TotalMinutes = totals?.Minutes ?? 0,
            HasSessions = hasSessions
        };
    }

    public async Task<IReadOnlyList<StudySessionListItemViewModel>> GetRecentAsync(int count, string userId)
    {
        return await context.StudySessions
            .AsNoTracking()
            .OwnedBy(userId)
            .OrderByDescending(s => s.Date)
            .ThenByDescending(s => s.Id)
            .Take(count)
            .Select(s => new StudySessionListItemViewModel
            {
                Id = s.Id,
                StudyPlaceId = s.StudyPlaceId,
                PlaceName = s.StudyPlace.Name,
                Date = s.Date,
                DurationMinutes = s.DurationMinutes,
                Notes = s.Notes
            })
            .ToListAsync();
    }

    public async Task<StudySessionListItemViewModel?> GetAsync(int id, string userId)
    {
        return await context.StudySessions
            .AsNoTracking()
            .OwnedBy(userId)
            .Where(s => s.Id == id)
            .Select(s => new StudySessionListItemViewModel
            {
                Id = s.Id,
                StudyPlaceId = s.StudyPlaceId,
                PlaceName = s.StudyPlace.Name,
                Date = s.Date,
                DurationMinutes = s.DurationMinutes,
                Notes = s.Notes
            })
            .FirstOrDefaultAsync();
    }

    public async Task<StudySessionEditViewModel?> GetForEditAsync(int id, string userId)
    {
        return await context.StudySessions
            .AsNoTracking()
            .OwnedBy(userId)
            .Where(s => s.Id == id)
            .Select(s => new StudySessionEditViewModel
            {
                Id = s.Id,
                StudyPlaceId = s.StudyPlaceId,
                Date = s.Date,
                DurationMinutes = s.DurationMinutes,
                Notes = s.Notes
            })
            .FirstOrDefaultAsync();
    }

    public async Task<StudySessionChangeResult> UpdateAsync(StudySessionEditViewModel model, string userId)
    {
        // As when recording a session: the place cannot be hidden or deleted between the check and the update.
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);

        if (!await PlaceExistsAsync(model.StudyPlaceId!.Value, userId))
        {
            return StudySessionChangeResult.PlaceUnavailable;
        }

        // The owner is not among the updated columns, so a session never changes hands.
        var updatedRows = await context.StudySessions
            .OwnedBy(userId)
            .Where(s => s.Id == model.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.StudyPlaceId, model.StudyPlaceId.Value)
                .SetProperty(s => s.Date, model.Date!.Value)
                .SetProperty(s => s.DurationMinutes, model.DurationMinutes!.Value)
                .SetProperty(s => s.Notes, model.Notes));

        if (updatedRows == 0)
        {
            return StudySessionChangeResult.NotFound;
        }

        await transaction.CommitAsync();

        return StudySessionChangeResult.Success;
    }

    public async Task<bool> DeleteAsync(int id, string userId)
    {
        var deletedRows = await context.StudySessions
            .OwnedBy(userId)
            .Where(s => s.Id == id)
            .ExecuteDeleteAsync();

        return deletedRows > 0;
    }

    // Equal values are ordered by date and id, so a page never repeats or skips a session.
    private static IQueryable<StudySession> Sort(IQueryable<StudySession> query, SessionSort sort)
    {
        return sort switch
        {
            SessionSort.OldestFirst => query.OrderBy(s => s.Date).ThenBy(s => s.Id),
            SessionSort.LongestDuration => query.OrderByDescending(s => s.DurationMinutes).ThenByDescending(s => s.Date).ThenByDescending(s => s.Id),
            SessionSort.ShortestDuration => query.OrderBy(s => s.DurationMinutes).ThenByDescending(s => s.Date).ThenByDescending(s => s.Id),
            _ => query.OrderByDescending(s => s.Date).ThenByDescending(s => s.Id)
        };
    }
}
