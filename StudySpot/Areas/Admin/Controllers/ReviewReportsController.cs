using Microsoft.AspNetCore.Mvc;
using StudySpot.Services;
using StudySpot.ViewModels.Admin;
using StudySpot.ViewModels.Pagination;

namespace StudySpot.Areas.Admin.Controllers;

// Not the same as the controller of the public pages, where users make the reports.
public class ReviewReportsController : AdminController
{
    private readonly IReviewModerationService moderationService;

    public ReviewReportsController(IReviewModerationService moderationService)
    {
        this.moderationService = moderationService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? page)
        => View(await moderationService.GetPageAsync(PaginationViewModel.ParsePage(page)));

    // The page belongs to the list of the reports, the list page to the list of the reviews.
    [HttpGet]
    public async Task<IActionResult> Details(int id, string? page, string? listPage)
    {
        var model = await moderationService.GetDetailsAsync(id, PaginationViewModel.ParsePage(page));

        if (model == null)
        {
            return NotFound();
        }

        model.Review.ListPage = ReturnPage(listPage);
        model.Reports.Pagination.Action = nameof(Details);
        model.Reports.Pagination.RouteValues["id"] = id.ToString();

        if (model.Review.ListPage != null)
        {
            model.Reports.Pagination.RouteValues["listPage"] = model.Review.ListPage.ToString()!;
        }

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Dismiss(int id, ReviewModerationCheckViewModel seen, string? listPage)
        => await ConfirmationAsync(id, seen, listPage);

    [HttpPost]
    [ActionName("Dismiss")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DismissConfirmed(
        [FromRoute] int id, ReviewModerationCheckViewModel seen, string? listPage)
    {
        var result = await moderationService.DismissAsync(id, seen);

        return Finish(result, id, listPage, "The reports were dismissed. The review stays visible.");
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, ReviewModerationCheckViewModel seen, string? listPage)
        => await ConfirmationAsync(id, seen, listPage);

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(
        [FromRoute] int id, ReviewModerationCheckViewModel seen, string? listPage)
    {
        var result = await moderationService.DeleteAsync(id, seen);

        return Finish(result, id, listPage, "The review and its reports were deleted.");
    }

    // The view of the action with the same name as the caller. The details page links here with what the
    // administrator saw there. A different review or reports, or no such values at all, means looking again.
    private async Task<IActionResult> ConfirmationAsync(int id, ReviewModerationCheckViewModel seen, string? listPage)
    {
        var model = await moderationService.GetAsync(id);

        if (model == null)
        {
            return NotFound();
        }

        if (!seen.IsSame(model.ReportsCount, model.LastReportId, model.ModifiedTicks))
        {
            TempData["InfoMessage"] = "The review or its reports are not the same as when you looked at them. Please check the current information and decide again.";

            return RedirectToAction(nameof(Details), new { id, listPage = ReturnPage(listPage) });
        }

        model.ListPage = ReturnPage(listPage);

        return View(model);
    }

    private IActionResult Finish(ReviewModerationResult result, int id, string? listPage, string successMessage)
    {
        var page = ReturnPage(listPage);

        if (result == ReviewModerationResult.Changed)
        {
            // The details show what the review and its reports look like now.
            TempData["InfoMessage"] = "The review or its reports changed while you were deciding. Nothing was done. Please check the current information.";

            return RedirectToAction(nameof(Details), new { id, listPage = page });
        }

        if (result == ReviewModerationResult.Success)
        {
            TempData["SuccessMessage"] = successMessage;
        }
        else
        {
            TempData["InfoMessage"] = "That review was already removed or has no pending reports.";
        }

        // The list shows the last page when the one the administrator came from is no longer there.
        return RedirectToAction(nameof(Index), new { page });
    }

    // Only a page number is ever taken from the request, never an address. The first page is not written out.
    private static int? ReturnPage(string? listPage)
    {
        var page = PaginationViewModel.ParsePage(listPage);

        return page > 1 ? page : null;
    }
}
