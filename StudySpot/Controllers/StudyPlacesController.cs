using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using StudySpot.Common;
using StudySpot.Services;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudyPlaces;

namespace StudySpot.Controllers;

[Authorize]
public class StudyPlacesController : Controller
{
    private readonly IStudyPlaceService studyPlaceService;
    private readonly IFavoriteService favoriteService;
    private readonly IReviewService reviewService;

    public StudyPlacesController(
        IStudyPlaceService studyPlaceService,
        IFavoriteService favoriteService,
        IReviewService reviewService)
    {
        this.studyPlaceService = studyPlaceService;
        this.favoriteService = favoriteService;
        this.reviewService = reviewService;
    }

    [AllowAnonymous]
    public async Task<IActionResult> Index(string? search, int? typeId, string? page)
    {
        // A malformed or unknown type id is an error, not something to ignore silently.
        if (!ModelState.IsValid)
        {
            return NotFound();
        }

        var placeTypes = await studyPlaceService.GetPlaceTypesAsync();

        if (typeId.HasValue && placeTypes.All(t => t.Id != typeId.Value))
        {
            return NotFound();
        }

        search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var result = await studyPlaceService.GetPageAsync(
            search, typeId, User.GetUserId(), PaginationViewModel.ParsePage(page));

        if (search != null)
        {
            result.Pagination.RouteValues["search"] = search;
        }

        if (typeId.HasValue)
        {
            result.Pagination.RouteValues["typeId"] = typeId.Value.ToString(CultureInfo.InvariantCulture);
        }

        var model = new StudyPlaceIndexViewModel
        {
            Search = search,
            PlaceTypeId = typeId,
            PlaceTypes = placeTypes
                .Select(t => new SelectListItem(t.Name, t.Id.ToString(), t.Id == typeId))
                .ToList(),
            Places = result.Items,
            Pagination = result.Pagination
        };

        return View(model);
    }

    [AllowAnonymous]
    public async Task<IActionResult> Details(int id, string? page)
    {
        var userId = User.GetUserId();
        var place = await studyPlaceService.GetDetailsAsync(id, userId);

        if (place == null)
        {
            return NotFound();
        }

        place.IsFavorite = userId != null && await favoriteService.IsFavoriteAsync(id, userId);

        if (place.IsPublic)
        {
            place.Reviews = await reviewService.GetForPlaceAsync(id, userId, PaginationViewModel.ParsePage(page));
            place.Reviews.Pagination.Action = nameof(Details);
            place.Reviews.Pagination.Fragment = "reviews";
            place.Reviews.Pagination.RouteValues["id"] = id.ToString(CultureInfo.InvariantCulture);
        }

        return View(place);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var model = new StudyPlaceFormViewModel();
        await LoadPlaceTypesAsync(model);

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StudyPlaceFormViewModel model)
    {
        await ValidatePlaceTypeAsync(model);

        if (!ModelState.IsValid)
        {
            await LoadPlaceTypesAsync(model);

            return View(model);
        }

        var id = await studyPlaceService.CreateAsync(model, UserId);
        TempData["SuccessMessage"] = "The study place was added.";

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var model = await studyPlaceService.GetForEditAsync(id, UserId);

        if (model == null)
        {
            return NotFound();
        }

        await LoadPlaceTypesAsync(model);

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromRoute] int id, StudyPlaceEditViewModel model)
    {
        if (!await studyPlaceService.IsOwnerAsync(id, UserId))
        {
            return NotFound();
        }

        model.Id = id;

        await ValidatePlaceTypeAsync(model);

        if (!ModelState.IsValid)
        {
            await LoadPlaceTypesAsync(model);

            return View(model);
        }

        var result = await studyPlaceService.UpdateAsync(model, UserId);

        if (result == StudyPlaceChangeResult.NotFound)
        {
            return NotFound();
        }

        if (result is StudyPlaceChangeResult.UsedByOthers or StudyPlaceChangeResult.Reviewed)
        {
            var reason = result == StudyPlaceChangeResult.Reviewed
                ? "have reviewed it"
                : "have recorded study sessions here";
            ModelState.AddModelError(
                nameof(model.IsPublic), $"This place has to stay public because other users {reason}.");
            await LoadPlaceTypesAsync(model);

            return View(model);
        }

        TempData["SuccessMessage"] = "The study place was updated.";

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var model = await studyPlaceService.GetForDeleteAsync(id, UserId);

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
        var result = await studyPlaceService.DeleteAsync(id, UserId);

        if (result == StudyPlaceChangeResult.NotFound)
        {
            return NotFound();
        }

        if (result is StudyPlaceChangeResult.UsedByOthers or StudyPlaceChangeResult.Reviewed)
        {
            // The confirmation page explains why the place cannot be deleted.
            return await Delete(id);
        }

        TempData["SuccessMessage"] = "The study place was deleted.";

        return RedirectToAction(nameof(Index));
    }

    // Only for the actions that require a signed-in user.
    private string UserId => User.GetUserId()!;

    private async Task ValidatePlaceTypeAsync(StudyPlaceFormViewModel model)
    {
        if (model.PlaceTypeId.HasValue && !await studyPlaceService.PlaceTypeExistsAsync(model.PlaceTypeId.Value))
        {
            ModelState.AddModelError(nameof(model.PlaceTypeId), "Please select a valid place type.");
        }
    }

    private async Task LoadPlaceTypesAsync(StudyPlaceFormViewModel model)
    {
        var placeTypes = await studyPlaceService.GetPlaceTypesAsync();

        model.PlaceTypes = placeTypes
            .Select(t => new SelectListItem(t.Name, t.Id.ToString(), t.Id == model.PlaceTypeId))
            .ToList();
    }
}
