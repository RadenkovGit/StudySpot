using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Common;
using StudySpot.Services;
using StudySpot.ViewModels.Reviews;

namespace StudySpot.Controllers;

[Authorize]
public class ReviewsController : Controller
{
    private readonly IReviewService reviewService;

    public ReviewsController(IReviewService reviewService)
    {
        this.reviewService = reviewService;
    }

    [HttpGet]
    public async Task<IActionResult> Create(int placeId)
    {
        var (result, placeName) = await reviewService.CheckCreateAsync(placeId, UserId);

        if (result == ReviewCreateResult.PlaceNotFound)
        {
            return NotFound();
        }

        if (result != ReviewCreateResult.Success)
        {
            return RedirectRefused(result, placeId);
        }

        return View(new ReviewFormViewModel { StudyPlaceId = placeId, PlaceName = placeName! });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([FromQuery] int placeId, ReviewFormViewModel model)
    {
        var (result, placeName) = await reviewService.CheckCreateAsync(placeId, UserId);

        // The place can be hidden or deleted after the check above, so saving checks it again.
        if (result == ReviewCreateResult.Success && ModelState.IsValid)
        {
            result = await reviewService.CreateAsync(placeId, model, UserId);

            if (result == ReviewCreateResult.Success)
            {
                TempData["SuccessMessage"] = "Your review was added.";

                return RedirectToPlace(placeId);
            }
        }

        if (result != ReviewCreateResult.Success)
        {
            return RedirectRefused(result, placeId);
        }

        model.StudyPlaceId = placeId;
        model.PlaceName = placeName!;

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var model = await reviewService.GetOwnAsync(id, UserId);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromRoute] int id, ReviewEditViewModel model)
    {
        var review = await reviewService.GetOwnAsync(id, UserId);

        if (review == null)
        {
            return NotFound();
        }

        model.Id = id;

        if (!ModelState.IsValid)
        {
            model.StudyPlaceId = review.StudyPlaceId;
            model.PlaceName = review.PlaceName;

            return View(model);
        }

        var placeId = await reviewService.UpdateAsync(model, UserId);

        if (placeId == null)
        {
            return NotFound();
        }

        TempData["SuccessMessage"] = "Your review was updated.";

        return RedirectToPlace(placeId.Value);
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var model = await reviewService.GetOwnAsync(id, UserId);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed([FromRoute] int id)
    {
        var placeId = await reviewService.DeleteAsync(id, UserId);

        if (placeId == null)
        {
            return NotFound();
        }

        TempData["SuccessMessage"] = "Your review was deleted.";

        return RedirectToPlace(placeId.Value);
    }

    private string UserId => User.GetUserId()!;

    private RedirectToActionResult RedirectToPlace(int id) => RedirectToAction("Details", "StudyPlaces", new { id });

    private RedirectToActionResult RedirectRefused(ReviewCreateResult result, int placeId)
    {
        if (result == ReviewCreateResult.PlaceNotFound)
        {
            // The same answer for a hidden and a missing place, so it says nothing about hidden ones.
            TempData["InfoMessage"] = "That place is not available, so your review was not saved.";

            return RedirectToAction("Index", "StudyPlaces");
        }

        TempData["InfoMessage"] = result == ReviewCreateResult.OwnPlace
            ? "You cannot review your own place."
            : "You have already reviewed this place. You can edit your review.";

        return RedirectToPlace(placeId);
    }
}
