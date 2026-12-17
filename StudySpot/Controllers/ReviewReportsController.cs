using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Common;
using StudySpot.Services;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.ReviewReports;

namespace StudySpot.Controllers;

[Authorize]
public class ReviewReportsController : Controller
{
    private readonly IReviewReportService reviewReportService;

    public ReviewReportsController(IReviewReportService reviewReportService)
    {
        this.reviewReportService = reviewReportService;
    }

    // The id is that of the review. The page only says where to return to.
    [HttpGet]
    public async Task<IActionResult> Create([FromRoute] int id, string? page)
    {
        var (result, form) = await reviewReportService.CheckAsync(id, UserId);

        if (result == ReviewReportResult.ReviewNotFound)
        {
            return NotFound();
        }

        if (result != ReviewReportResult.Success)
        {
            return RedirectRefused(result, form!.StudyPlaceId, page);
        }

        form!.ReviewsPage = ReviewsPage(page);

        return View(form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([FromRoute] int id, string? page, ReviewReportFormViewModel model)
    {
        var (result, form) = await reviewReportService.CheckAsync(id, UserId);

        // The review can be deleted after the check above, so saving checks it again.
        if (result == ReviewReportResult.Success && ModelState.IsValid)
        {
            result = await reviewReportService.CreateAsync(id, model, UserId);

            if (result == ReviewReportResult.Success)
            {
                TempData["SuccessMessage"] = "Thank you. An administrator will review your report.";

                return RedirectToReviews(form!.StudyPlaceId, page);
            }
        }

        if (result != ReviewReportResult.Success)
        {
            return RedirectRefused(result, form?.StudyPlaceId, page);
        }

        form!.Reason = model.Reason;
        form.Details = model.Details;
        form.ReviewsPage = ReviewsPage(page);

        return View(form);
    }

    private string UserId => User.GetUserId()!;

    private static int ReviewsPage(string? page) => Math.Max(PaginationViewModel.ParsePage(page), 1);

    private RedirectToActionResult RedirectToReviews(int placeId, string? page)
    {
        var number = ReviewsPage(page);

        return RedirectToAction(
            "Details", "StudyPlaces", new { id = placeId, page = number > 1 ? number : (int?)null }, "reviews");
    }

    // The place is unknown when the review is gone.
    private RedirectToActionResult RedirectRefused(ReviewReportResult result, int? placeId, string? page)
    {
        if (result == ReviewReportResult.ReviewNotFound || placeId == null)
        {
            TempData["InfoMessage"] = "That review is no longer available, so your report was not submitted.";

            return RedirectToAction("Index", "StudyPlaces");
        }

        TempData["InfoMessage"] = result == ReviewReportResult.OwnReview
            ? "You cannot report your own review."
            : "You have already reported this review.";

        return RedirectToReviews(placeId.Value, page);
    }
}
