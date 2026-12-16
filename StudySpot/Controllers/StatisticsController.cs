using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Common;
using StudySpot.Services;
using StudySpot.ViewModels.Statistics;

namespace StudySpot.Controllers;

[Authorize]
public class StatisticsController : Controller
{
    private readonly IStudyStatisticsService studyStatisticsService;

    public StatisticsController(IStudyStatisticsService studyStatisticsService)
    {
        this.studyStatisticsService = studyStatisticsService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string[]? period)
        => View(await studyStatisticsService.GetAsync(ParsePeriod(period), User.GetUserId()!));

    // Only a single value that is exactly the name of a period counts.
    private static StatisticsPeriod ParsePeriod(string[]? values)
        => values is [var name] && Enum.GetNames<StatisticsPeriod>().Contains(name)
            ? Enum.Parse<StatisticsPeriod>(name)
            : StatisticsPeriod.ThisWeek;
}
