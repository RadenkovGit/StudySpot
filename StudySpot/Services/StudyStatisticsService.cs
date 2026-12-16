using Microsoft.EntityFrameworkCore;
using StudySpot.Common;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.Statistics;

namespace StudySpot.Services;

public class StudyStatisticsService : IStudyStatisticsService
{
    private const int TopPlacesCount = 5;
    private const int RecentDaysCount = 30;
    private const int DaysInWeek = 7;

    private readonly StudySpotDbContext context;
    private readonly TimeProvider timeProvider;

    public StudyStatisticsService(StudySpotDbContext context, TimeProvider timeProvider)
    {
        this.context = context;
        this.timeProvider = timeProvider;
    }

    public async Task<StudyStatisticsViewModel> GetAsync(StatisticsPeriod period, string userId)
    {
        var today = Today;
        var from = StartOf(period, today);

        var ownSessions = context.StudySessions.AsNoTracking().OwnedBy(userId);
        var sessions = InPeriod(ownSessions, from, today);

        var model = new StudyStatisticsViewModel { Period = period, From = from, To = today };

        var totals = await sessions
            .GroupBy(s => 1)
            .Select(g => new
            {
                Count = g.Count(),
                Minutes = g.Sum(s => (long)s.DurationMinutes),
                Longest = g.Max(s => s.DurationMinutes),
                Days = g.Select(s => s.Date).Distinct().Count(),
                Places = g.Select(s => s.StudyPlaceId).Distinct().Count()
            })
            .SingleOrDefaultAsync();

        if (totals == null)
        {
            // Without sessions in the period it is only worth asking whether there are any at all.
            model.HasSessions = await ownSessions.AnyAsync();
            model.Weekdays = ToWeekdays(new Dictionary<int, long>());

            return model;
        }

        model.HasSessions = true;
        model.SessionsCount = totals.Count;
        model.TotalMinutes = totals.Minutes;
        model.LongestMinutes = totals.Longest;
        model.StudyDaysCount = totals.Days;
        model.PlacesCount = totals.Places;
        model.Weekdays = ToWeekdays(await GetWeekdayMinutesAsync(sessions));
        model.TopPlaces = await GetTopPlacesAsync(sessions, userId, totals.Minutes);

        return model;
    }

    public async Task<WeekSummaryViewModel> GetWeekSummaryAsync(string userId)
    {
        var today = Today;
        var from = CalendarWeek.StartOf(today);

        var totals = await InPeriod(context.StudySessions.OwnedBy(userId), from, today)
            .GroupBy(s => 1)
            .Select(g => new
            {
                Count = g.Count(),
                Minutes = g.Sum(s => (long)s.DurationMinutes),
                Days = g.Select(s => s.Date).Distinct().Count()
            })
            .SingleOrDefaultAsync();

        return new WeekSummaryViewModel
        {
            From = from,
            To = today,
            SessionsCount = totals?.Count ?? 0,
            TotalMinutes = totals?.Minutes ?? 0,
            StudyDaysCount = totals?.Days ?? 0
        };
    }

    private DateOnly Today => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

    // Sessions dated after today are never counted. Without a first day the period has no beginning.
    private static IQueryable<StudySession> InPeriod(IQueryable<StudySession> sessions, DateOnly? from, DateOnly today)
    {
        sessions = sessions.Where(s => s.Date <= today);

        return from.HasValue ? sessions.Where(s => s.Date >= from.Value) : sessions;
    }

    // 1 January 0001, day number 0, is a Monday, so the remainder is 0 for Monday and 6 for Sunday.
    private static Task<Dictionary<int, long>> GetWeekdayMinutesAsync(IQueryable<StudySession> sessions)
    {
        return sessions
            .GroupBy(s => s.Date.DayNumber % DaysInWeek)
            .Select(g => new { Day = g.Key, Minutes = g.Sum(s => (long)s.DurationMinutes) })
            .ToDictionaryAsync(d => d.Day, d => d.Minutes);
    }

    private async Task<IReadOnlyList<PlaceStatisticsViewModel>> GetTopPlacesAsync(
        IQueryable<StudySession> sessions, string userId, long periodMinutes)
    {
        // The name is read only from a place that the user can see. The time counts for any place.
        return await sessions
            .GroupBy(s => s.StudyPlaceId)
            .Select(g => new { PlaceId = g.Key, Count = g.Count(), Minutes = g.Sum(s => (long)s.DurationMinutes) })
            .LeftJoin(
                context.StudyPlaces.VisibleTo(userId),
                total => total.PlaceId,
                place => place.Id,
                (total, place) => new { total.PlaceId, total.Count, total.Minutes, Name = place == null ? null : place.Name })
            .OrderByDescending(p => p.Minutes)
            .ThenByDescending(p => p.Count)
            .ThenBy(p => p.Name)
            .ThenBy(p => p.PlaceId)
            .Take(TopPlacesCount)
            .Select(p => new PlaceStatisticsViewModel
            {
                PlaceId = p.PlaceId,
                Name = p.Name,
                SessionsCount = p.Count,
                Minutes = p.Minutes,
                PeriodMinutes = periodMinutes
            })
            .ToListAsync();
    }

    private static DateOnly? StartOf(StatisticsPeriod period, DateOnly today) => period switch
    {
        StatisticsPeriod.ThisMonth => new DateOnly(today.Year, today.Month, 1),
        // Today is one of the days.
        StatisticsPeriod.Last30Days => today.AddDays(1 - RecentDaysCount),
        StatisticsPeriod.AllTime => null,
        _ => CalendarWeek.StartOf(today)
    };

    private static List<WeekdayStatisticsViewModel> ToWeekdays(Dictionary<int, long> minutes)
    {
        var busiest = minutes.Values.DefaultIfEmpty().Max();

        return Enumerable.Range(0, DaysInWeek)
            .Select(day => new WeekdayStatisticsViewModel
            {
                // DayOfWeek starts with Sunday.
                Day = (DayOfWeek)((day + 1) % DaysInWeek),
                Minutes = minutes.GetValueOrDefault(day),
                BusiestMinutes = busiest
            })
            .ToList();
    }
}
