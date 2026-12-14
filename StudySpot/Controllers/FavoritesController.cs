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

    public FavoritesController(IFavoriteService favoriteService)
    {
        this.favoriteService = favoriteService;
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
        TempData["SuccessMessage"] = "The place was removed from your favorites.";

        if (page == null)
        {
            return RedirectToPlace(id);
        }

        return RedirectToAction(nameof(Index), new { page = Math.Max(PaginationViewModel.ParsePage(page), 1) });
    }

    private string UserId => User.GetUserId()!;

    private RedirectToActionResult RedirectToPlace(int id) => RedirectToAction("Details", "StudyPlaces", new { id });
}
