using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using StudySpot.Common;
using StudySpot.Services;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.Controllers;

[Authorize]
public class StudySessionsController : Controller
{
    private readonly IStudySessionService studySessionService;

    public StudySessionsController(IStudySessionService studySessionService)
    {
        this.studySessionService = studySessionService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? placeId, string? page)
    {
        if (!ModelState.IsValid)
        {
            return NotFound();
        }

        var model = new StudySessionHistoryViewModel { PlaceId = placeId };

        if (placeId.HasValue)
        {
            model.PlaceName = await studySessionService.GetPlaceNameAsync(placeId.Value, UserId);

            if (model.PlaceName == null)
            {
                return NotFound();
            }
        }

        var result = await studySessionService.GetHistoryAsync(placeId, UserId, PaginationViewModel.ParsePage(page));

        if (placeId.HasValue)
        {
            result.Pagination.RouteValues["placeId"] = placeId.Value.ToString(CultureInfo.InvariantCulture);
        }

        model.Sessions = result.Items;
        model.Pagination = result.Pagination;

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var session = await studySessionService.GetAsync(id, UserId);

        if (session == null)
        {
            return NotFound();
        }

        return View(session);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed([FromRoute] int id)
    {
        if (!await studySessionService.DeleteAsync(id, UserId))
        {
            return NotFound();
        }

        TempData["SuccessMessage"] = "The study session was deleted.";

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? placeId)
    {
        // A malformed or unknown placeId is an error, not something to ignore silently.
        if (!ModelState.IsValid || (placeId.HasValue && !await studySessionService.PlaceExistsAsync(placeId.Value, UserId)))
        {
            return NotFound();
        }

        var model = new StudySessionFormViewModel
        {
            StudyPlaceId = placeId,
            Date = Today
        };
        await LoadFormDataAsync(model);

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StudySessionFormViewModel model)
    {
        if (model.StudyPlaceId.HasValue && !await studySessionService.PlaceExistsAsync(model.StudyPlaceId.Value, UserId))
        {
            AddInvalidPlaceError();
        }

        ValidateDate(model);

        // The place can be hidden or deleted after the check above, so saving checks it again.
        if (ModelState.IsValid && !await studySessionService.CreateAsync(model, UserId))
        {
            AddInvalidPlaceError();
        }

        if (!ModelState.IsValid)
        {
            await LoadFormDataAsync(model);

            return View(model);
        }

        TempData["SuccessMessage"] = "The study session was recorded.";

        return RedirectToAction("Details", "StudyPlaces", new { id = model.StudyPlaceId });
    }

    private string UserId => User.GetUserId()!;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private void AddInvalidPlaceError()
        => ModelState.AddModelError(nameof(StudySessionFormViewModel.StudyPlaceId), "Please select a valid place.");

    private void ValidateDate(StudySessionFormViewModel model)
    {
        if (model.Date > Today)
        {
            ModelState.AddModelError(nameof(model.Date), "The date cannot be in the future.");
        }
        else if (model.Date < SessionMinDate)
        {
            ModelState.AddModelError(nameof(model.Date), $"The date cannot be before {FormatDate(SessionMinDate)}.");
        }
    }

    private static string FormatDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task LoadFormDataAsync(StudySessionFormViewModel model)
    {
        var places = await studySessionService.GetPlaceOptionsAsync(UserId);

        model.Places = places
            .Select(p => new SelectListItem(p.Name, p.Id.ToString(), p.Id == model.StudyPlaceId))
            .ToList();
        model.MinDate = FormatDate(SessionMinDate);
        model.MaxDate = FormatDate(Today);
    }
}
