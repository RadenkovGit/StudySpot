using Microsoft.EntityFrameworkCore;
using StudySpot.Common;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.Statistics;
using StudySpot.ViewModels.StudyGoals;
using static StudySpot.Common.PaginationConstants;

namespace StudySpot.Services;

public class StudyGoalService : IStudyGoalService
{
    private readonly StudySpotDbContext context;
    private readonly TimeProvider timeProvider;

    public StudyGoalService(StudySpotDbContext context, TimeProvider timeProvider)
    {
        this.context = context;
        this.timeProvider = timeProvider;
    }

    public DateOnly Today => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

    private DateOnly CurrentWeekStart => CalendarWeek.StartOf(Today);

    public async Task<StudyGoalIndexViewModel> GetOverviewAsync(string userId, int page)
    {
        var today = Today;
        var currentWeek = CalendarWeek.StartOf(today);
        var goals = context.StudyGoals.AsNoTracking().OwnedBy(userId);
        var sessions = context.StudySessions.OwnedBy(userId).Where(s => s.Date <= today);

        var currentGoal = await WithProgress(goals.Where(g => g.WeekStartDate == currentWeek), sessions, currentWeek)
            .FirstOrDefaultAsync();

        // The current week is shown on its own, so it is not repeated in the list.
        var others = goals.Where(g => g.WeekStartDate != currentWeek);
        var pagination = new PaginationViewModel(page, PageSize, await others.CountAsync());

        var listed = others
            .OrderByDescending(g => g.WeekStartDate)
            .Skip(pagination.Skip)
            .Take(pagination.PageSize);

        return new StudyGoalIndexViewModel
        {
            Today = today,
            CurrentWeekStart = currentWeek,
            CurrentGoal = currentGoal,
            Goals = await WithProgress(listed, sessions, currentWeek).ToListAsync(),
            Pagination = pagination
        };
    }

    public async Task<StudyGoalListItemViewModel?> GetCurrentAsync(WeekSummaryViewModel week, string userId)
    {
        var goal = await context.StudyGoals
            .OwnedBy(userId)
            .Where(g => g.WeekStartDate == week.From)
            .Select(g => new StudyGoalListItemViewModel
            {
                Id = g.Id,
                WeekStartDate = g.WeekStartDate,
                TargetMinutes = g.TargetMinutes,
                Status = StudyGoalStatus.Current
            })
            .SingleOrDefaultAsync();

        if (goal != null)
        {
            goal.StudiedMinutes = week.TotalMinutes;
        }

        return goal;
    }

    public async Task<StudyGoalListItemViewModel?> GetAsync(int id, string userId)
    {
        var currentWeek = CurrentWeekStart;

        return await context.StudyGoals
            .AsNoTracking()
            .OwnedBy(userId)
            .Where(g => g.Id == id)
            .Select(g => new StudyGoalListItemViewModel
            {
                Id = g.Id,
                WeekStartDate = g.WeekStartDate,
                TargetMinutes = g.TargetMinutes,
                Status = StatusOf(g.WeekStartDate, currentWeek)
            })
            .FirstOrDefaultAsync();
    }

    public async Task<StudyGoalChangeResult> CheckWeekAsync(DateOnly date, string userId)
    {
        if (date > CalendarWeek.LastSupportedDate)
        {
            return StudyGoalChangeResult.UnsupportedDate;
        }

        var weekStart = CalendarWeek.StartOf(date);

        if (weekStart < CurrentWeekStart)
        {
            return StudyGoalChangeResult.PastWeek;
        }

        return await HasGoalAsync(weekStart, userId)
            ? StudyGoalChangeResult.DuplicateWeek
            : StudyGoalChangeResult.Success;
    }

    public async Task<StudyGoalChangeResult> CreateAsync(StudyGoalFormViewModel model, string userId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        var check = await CheckWeekAsync(model.Date!.Value, userId);

        if (check != StudyGoalChangeResult.Success)
        {
            return check;
        }

        var goal = new StudyGoal
        {
            UserId = userId,
            WeekStartDate = CalendarWeek.StartOf(model.Date.Value),
            TargetMinutes = model.TargetMinutes
        };
        context.StudyGoals.Add(goal);

        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            context.Entry(goal).State = EntityState.Detached;

            // Another request can add the goal of this week after the check above. The unique index then
            // refuses this one. Any other failure is not expected and is not hidden.
            if (await HasGoalAsync(goal.WeekStartDate, userId))
            {
                return StudyGoalChangeResult.DuplicateWeek;
            }

            throw;
        }

        return StudyGoalChangeResult.Success;
    }

    public async Task<StudyGoalChangeResult> UpdateAsync(int id, int targetMinutes, string userId)
    {
        // The owner and the week are not among the updated columns, so a goal never moves.
        var updatedRows = await Changeable(id, userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(g => g.TargetMinutes, targetMinutes));

        return updatedRows > 0 ? StudyGoalChangeResult.Success : await RefusalAsync(id, userId);
    }

    public async Task<StudyGoalChangeResult> DeleteAsync(int id, string userId)
    {
        var deletedRows = await Changeable(id, userId).ExecuteDeleteAsync();

        return deletedRows > 0 ? StudyGoalChangeResult.Success : await RefusalAsync(id, userId);
    }

    // The conditions are part of the change itself, so a week that has just ended cannot be changed either.
    private IQueryable<StudyGoal> Changeable(int id, string userId)
    {
        var currentWeek = CurrentWeekStart;

        return context.StudyGoals
            .OwnedBy(userId)
            .Where(g => g.Id == id && g.WeekStartDate >= currentWeek);
    }

    private async Task<StudyGoalChangeResult> RefusalAsync(int id, string userId)
    {
        return await context.StudyGoals.OwnedBy(userId).AnyAsync(g => g.Id == id)
            ? StudyGoalChangeResult.PastWeek
            : StudyGoalChangeResult.NotFound;
    }

    private Task<bool> HasGoalAsync(DateOnly weekStart, string userId)
        => context.StudyGoals.OwnedBy(userId).AnyAsync(g => g.WeekStartDate == weekStart);

    // The sum is a subquery of the query of the goals, so the number of queries does not grow with them.
    // The week of an upcoming goal starts after today, so there is nothing to add up for it.
    private static IQueryable<StudyGoalListItemViewModel> WithProgress(
        IQueryable<StudyGoal> goals, IQueryable<StudySession> sessions, DateOnly currentWeek)
    {
        return goals.Select(g => new StudyGoalListItemViewModel
        {
            Id = g.Id,
            WeekStartDate = g.WeekStartDate,
            TargetMinutes = g.TargetMinutes,
            Status = StatusOf(g.WeekStartDate, currentWeek),
            StudiedMinutes = sessions
                .Where(s => s.Date >= g.WeekStartDate && s.Date <= g.WeekStartDate.AddDays(6))
                .Sum(s => (long)s.DurationMinutes)
        });
    }

    private static StudyGoalStatus StatusOf(DateOnly weekStart, DateOnly currentWeek)
        => weekStart == currentWeek ? StudyGoalStatus.Current
            : weekStart > currentWeek ? StudyGoalStatus.Upcoming
            : StudyGoalStatus.Past;
}
