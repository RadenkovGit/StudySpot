using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Common;
using StudySpot.Models;
using StudySpot.Services;
using StudySpot.ViewModels.Home;

namespace StudySpot.Controllers;

public class HomeController : Controller
{
    private const int RecentSessionsCount = 5;

    private readonly IStudySessionService studySessionService;
    private readonly IStudyGoalService studyGoalService;
    private readonly IStudyStatisticsService studyStatisticsService;

    public HomeController(
        IStudySessionService studySessionService,
        IStudyGoalService studyGoalService,
        IStudyStatisticsService studyStatisticsService)
    {
        this.studySessionService = studySessionService;
        this.studyGoalService = studyGoalService;
        this.studyStatisticsService = studyStatisticsService;
    }

    // Visitors get the introduction. Signed-in users get their own overview.
    public async Task<IActionResult> Index()
    {
        var userId = User.GetUserId();

        if (userId == null)
        {
            return View();
        }

        var week = await studyStatisticsService.GetWeekSummaryAsync(userId);

        return View("Overview", new HomeOverviewViewModel
        {
            Week = week,
            Goal = await studyGoalService.GetCurrentAsync(week, userId),
            RecentSessions = await studySessionService.GetRecentAsync(RecentSessionsCount, userId)
        });
    }

    // Error pages stay reachable for anonymous users and for failed POST requests.
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status()
    {
        // Opening the address directly is not an error of any request, so the page does not exist.
        if (HttpContext.Features.Get<IStatusCodeReExecuteFeature>() == null)
        {
            return PageNotFound();
        }

        // The re-executed request keeps the status code of the failed one.
        return Response.StatusCode switch
        {
            StatusCodes.Status404NotFound => View("NotFound"),
            StatusCodes.Status429TooManyRequests => View("TooManyRequests"),
            >= StatusCodes.Status500InternalServerError => ServerError(),
            _ => View("BadRequest")
        };
    }

    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        if (HttpContext.Features.Get<IExceptionHandlerFeature>() == null)
        {
            return PageNotFound();
        }

        return ServerError();
    }

    private ViewResult PageNotFound()
    {
        Response.StatusCode = StatusCodes.Status404NotFound;

        return View("NotFound");
    }

    private ViewResult ServerError()
    {
        return View("Error", new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
