using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Common;
using StudySpot.Services;
using StudySpot.ViewModels.Pagination;

namespace StudySpot.Controllers;

[Authorize]
public class FavoritesController : Controller
{
    private readonly IFavoriteService favoriteService;
    private readonly IStudyPlaceService studyPlaceService;

    public FavoritesController(IFavoriteService favoriteService, IStudyPlaceService studyPlaceService)
    {
        this.favoriteService = favoriteService;
        this.studyPlaceService = studyPlaceService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? page)
    {
        return View(await favoriteService.GetPageAsync(UserId, PaginationViewModel.ParsePage(page)));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add([FromRoute] int id)
    {
        if (!await favoriteService.AddAsync(id, UserId))
        {
            return NotFound();
        }

        TempData["SuccessMessage"] = "The place was added to your favorites.";

        return RedirectToPlace(id);
    }

    // The list of favorites sends its page number; the page of a place sends none.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove([FromRoute] int id, string? page)
    {
        await favoriteService.RemoveAsync(id, UserId);

        // The place can be hidden or deleted while its page is still open.
        if (page == null && !await CanSeePlaceAsync(id))
        {
            return RedirectFromUnavailablePlace();
        }

        TempData["SuccessMessage"] = "The place was removed from your favorites.";

        return page == null ? RedirectToPlace(id) : RedirectToList(page);
    }

    // Signing in after an expired form returns to its address with GET. These actions change nothing.
    [HttpGet]
    [ActionName(nameof(Add))]
    public async Task<IActionResult> ReturnToPlace([FromRoute] int id)
    {
        return await CanSeePlaceAsync(id) ? RedirectToPlace(id) : RedirectFromUnavailablePlace();
    }

    [HttpGet]
    [ActionName(nameof(Remove))]
    public async Task<IActionResult> ReturnAfterRemove([FromRoute] int id, string? page)
    {
        return page == null ? await ReturnToPlace(id) : RedirectToList(page);
    }

    private string UserId => User.GetUserId()!;

    private async Task<bool> CanSeePlaceAsync(int id) => await studyPlaceService.GetDetailsAsync(id, UserId) != null;

    private RedirectToActionResult RedirectToPlace(int id) => RedirectToAction("Details", "StudyPlaces", new { id });

    private RedirectToActionResult RedirectToList(string page)
        => RedirectToAction(nameof(Index), new { page = Math.Max(PaginationViewModel.ParsePage(page), 1) });

    private RedirectToActionResult RedirectFromUnavailablePlace()
    {
        TempData["InfoMessage"] = "That place is not available, so it is not among your favorites.";

        return RedirectToAction(nameof(Index));
    }
}
