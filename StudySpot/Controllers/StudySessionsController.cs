using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using StudySpot.Common;
using StudySpot.Services;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Common.PaginationConstants;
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
    public async Task<IActionResult> Index(StudySessionFilter filter, string[]? sort, string? page)
    {
        // A malformed place id is an error. Any other value that is not understood keeps its default.
        if (ModelState.GetValidationState("placeId") == ModelValidationState.Invalid)
        {
            return NotFound();
        }

        filter.Sort = StudySessionFilter.ParseSort(sort);
        ValidateDates(filter);

        var model = new StudySessionHistoryViewModel
        {
            Filter = filter,
            MinDate = FormatDate(SessionMinDate),
            MaxDate = FormatDate(Today)
        };

        if (filter.PlaceId.HasValue)
        {
            model.PlaceName = await studySessionService.GetPlaceNameAsync(filter.PlaceId.Value, UserId);

            if (model.PlaceName == null)
            {
                return NotFound();
            }
        }

        var places = await studySessionService.GetPlaceOptionsAsync(UserId);
        model.Places = places
            .Select(p => new SelectListItem(p.Name, p.Id.ToString(CultureInfo.InvariantCulture), p.Id == filter.PlaceId))
            .ToList();

        if (!ModelState.IsValid)
        {
            // Nothing is listed until the dates are valid, so the totals cannot describe a different range.
            model.HasSessions = true;
            model.Pagination = new PaginationViewModel(1, PageSize, 0);

            return View(model);
        }

        var history = await studySessionService.GetHistoryAsync(filter, UserId, PaginationViewModel.ParsePage(page));
        history.PlaceName = model.PlaceName;
        history.Places = model.Places;
        history.MinDate = model.MinDate;
        history.MaxDate = model.MaxDate;

        // The links to the other pages keep the filters and the order, but not the values that are the defaults.
        foreach (var (name, value) in filter.ToRouteValues())
        {
            history.Pagination.RouteValues[name] = value;
        }

        return View(history);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, string? placeId, string? from, string? to, string[]? sort, string? page)
    {
        var model = await studySessionService.GetForEditAsync(id, UserId);

        if (model == null)
        {
            return NotFound();
        }

        await LoadFormDataAsync(model);
        KeepHistoryPosition(StudySessionFilter.Parse(placeId, from, to, sort), page);

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromRoute] int id, StudySessionEditViewModel model, string? placeId, string? from, string? to, string[]? sort, string? page)
    {
        if (await studySessionService.GetAsync(id, UserId) == null)
        {
            return NotFound();
        }

        model.Id = id;

        await ValidatePlaceAsync(model);
        ValidateDate(model);

        if (ModelState.IsValid)
        {
            var result = await studySessionService.UpdateAsync(model, UserId);

            if (result == StudySessionChangeResult.NotFound)
            {
                return NotFound();
            }

            if (result == StudySessionChangeResult.PlaceUnavailable)
            {
                AddInvalidPlaceError();
            }
        }

        var filter = StudySessionFilter.Parse(placeId, from, to, sort);

        if (!ModelState.IsValid)
        {
            await LoadFormDataAsync(model);
            KeepHistoryPosition(filter, page);

            return View(model);
        }

        TempData["SuccessMessage"] = UpdatedMessage(filter, model);

        return RedirectToHistory(filter, page);
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, string? placeId, string? from, string? to, string[]? sort, string? page)
    {
        var session = await studySessionService.GetAsync(id, UserId);

        if (session == null)
        {
            return NotFound();
        }

        KeepHistoryPosition(StudySessionFilter.Parse(placeId, from, to, sort), page);

        return View(session);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed([FromRoute] int id, string? placeId, string? from, string? to, string[]? sort, string? page)
    {
        if (!await studySessionService.DeleteAsync(id, UserId))
        {
            return NotFound();
        }

        TempData["SuccessMessage"] = "The study session was deleted.";

        return RedirectToHistory(StudySessionFilter.Parse(placeId, from, to, sort), page);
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
        await ValidatePlaceAsync(model);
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

    private async Task ValidatePlaceAsync(StudySessionFormViewModel model)
    {
        if (model.StudyPlaceId.HasValue && !await studySessionService.PlaceExistsAsync(model.StudyPlaceId.Value, UserId))
        {
            AddInvalidPlaceError();
        }
    }

    private static int ParseHistoryPage(string? page) => Math.Max(PaginationViewModel.ParsePage(page), 1);

    // Only numbers, dates and the name of a sort are carried along, so a request cannot choose where it is sent afterwards.
    private void KeepHistoryPosition(StudySessionFilter filter, string? page)
    {
        var values = filter.ToRouteValues();
        values["page"] = ParseHistoryPage(page).ToString(CultureInfo.InvariantCulture);
        ViewData["HistoryRoute"] = values;
    }

    // A page that no longer exists is replaced by the history itself.
    private RedirectToActionResult RedirectToHistory(StudySessionFilter filter, string? page)
    {
        var values = filter.ToRouteValues();
        values["page"] = ParseHistoryPage(page).ToString(CultureInfo.InvariantCulture);

        return RedirectToAction(nameof(Index), new RouteValueDictionary(values.ToDictionary(v => v.Key, v => (object?)v.Value)));
    }

    private static string UpdatedMessage(StudySessionFilter filter, StudySessionEditViewModel model)
    {
        var otherPlace = filter.PlaceId.HasValue && filter.PlaceId != model.StudyPlaceId;
        var otherDate = model.Date < filter.From || model.Date > filter.To;

        var reason = (otherPlace, otherDate) switch
        {
            (true, true) => "It now belongs to another place and its date is outside the selected dates",
            (true, false) => "It now belongs to another place",
            (false, true) => "Its date is outside the selected dates",
            _ => null
        };

        return reason == null
            ? "The study session was updated."
            : $"The study session was updated. {reason}, so this list no longer shows it.";
    }

    // The binder has already rejected values that are not dates, which only leaves their message to replace.
    private void ValidateDates(StudySessionFilter filter)
    {
        ValidateBoundary("from", "From", filter.From);
        ValidateBoundary("to", "To", filter.To);

        if (ModelState.IsValid && filter.From > filter.To)
        {
            ModelState.AddModelError("to", "The To date cannot be earlier than the From date.");
        }
    }

    private void ValidateBoundary(string key, string label, DateOnly? date)
    {
        if (ModelState.GetValidationState(key) == ModelValidationState.Invalid)
        {
            ModelState.Remove(key);
            ModelState.AddModelError(key, $"The {label} date is not a valid date.");
        }
        else if (date > Today)
        {
            ModelState.AddModelError(key, $"The {label} date cannot be in the future.");
        }
        else if (date < SessionMinDate)
        {
            ModelState.AddModelError(key, $"The {label} date cannot be before {FormatDate(SessionMinDate)}.");
        }
    }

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
