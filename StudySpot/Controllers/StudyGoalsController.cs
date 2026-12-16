using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Common;
using StudySpot.Services;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudyGoals;

namespace StudySpot.Controllers;

[Authorize]
public class StudyGoalsController : Controller
{
    private readonly IStudyGoalService studyGoalService;

    public StudyGoalsController(IStudyGoalService studyGoalService)
    {
        this.studyGoalService = studyGoalService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? page)
        => View(await studyGoalService.GetOverviewAsync(UserId, PaginationViewModel.ParsePage(page)));

    [HttpGet]
    public IActionResult Create()
    {
        var model = new StudyGoalFormViewModel { Date = studyGoalService.Today, Minutes = 0 };
        SetDateLimits(model);

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StudyGoalFormViewModel model)
    {
        // Checked first, so a problem with the week is reported together with the other errors.
        if (model.Date.HasValue)
        {
            AddWeekError(await studyGoalService.CheckWeekAsync(model.Date.Value, UserId), model.Date.Value);
        }

        if (ModelState.IsValid)
        {
            // The week is checked again while saving, as it can be taken in the meantime.
            var result = await studyGoalService.CreateAsync(model, UserId);

            if (result == StudyGoalChangeResult.Success)
            {
                TempData["SuccessMessage"] = "Your study goal was created.";

                return RedirectToAction(nameof(Index));
            }

            AddWeekError(result, model.Date!.Value);
        }

        SetDateLimits(model);

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var goal = await studyGoalService.GetAsync(id, UserId);

        if (goal == null)
        {
            return NotFound();
        }

        if (!goal.CanChange)
        {
            return RedirectPast();
        }

        return View(new StudyGoalEditViewModel
        {
            Id = goal.Id,
            WeekStartDate = goal.WeekStartDate,
            Hours = goal.TargetMinutes / 60,
            Minutes = goal.TargetMinutes % 60
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromRoute] int id, StudyGoalEditViewModel model)
    {
        var goal = await studyGoalService.GetAsync(id, UserId);

        if (goal == null)
        {
            return NotFound();
        }

        if (!goal.CanChange)
        {
            return RedirectPast();
        }

        if (!ModelState.IsValid)
        {
            model.Id = goal.Id;
            model.WeekStartDate = goal.WeekStartDate;

            return View(model);
        }

        var result = await studyGoalService.UpdateAsync(id, model.TargetMinutes, UserId);

        return RedirectAfterChange(result, "Your study goal was updated.");
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var goal = await studyGoalService.GetAsync(id, UserId);

        if (goal == null)
        {
            return NotFound();
        }

        return goal.CanChange ? View(goal) : RedirectPast();
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed([FromRoute] int id)
    {
        var result = await studyGoalService.DeleteAsync(id, UserId);

        return RedirectAfterChange(result, "Your study goal was deleted.");
    }

    private string UserId => User.GetUserId()!;

    private IActionResult RedirectAfterChange(StudyGoalChangeResult result, string successMessage)
    {
        if (result == StudyGoalChangeResult.NotFound)
        {
            return NotFound();
        }

        // The week can end between opening the form and sending it.
        if (result == StudyGoalChangeResult.PastWeek)
        {
            return RedirectPast();
        }

        TempData["SuccessMessage"] = successMessage;

        return RedirectToAction(nameof(Index));
    }

    private RedirectToActionResult RedirectPast()
    {
        TempData["InfoMessage"] = "Goals of past weeks cannot be changed or deleted.";

        return RedirectToAction(nameof(Index));
    }

    private void AddWeekError(StudyGoalChangeResult result, DateOnly date)
    {
        var message = result switch
        {
            StudyGoalChangeResult.PastWeek => "You cannot create a goal for a past week.",
            StudyGoalChangeResult.DuplicateWeek =>
                $"You already have a goal for the week {FormatDate(CalendarWeek.StartOf(date))} to {FormatDate(CalendarWeek.EndOf(date))}.",
            StudyGoalChangeResult.UnsupportedDate => "Please choose an earlier date.",
            _ => null
        };

        if (message != null)
        {
            ModelState.AddModelError(nameof(StudyGoalFormViewModel.Date), message);
        }
    }

    // Any day of the current week can be chosen, also the ones that have passed.
    private void SetDateLimits(StudyGoalFormViewModel model)
    {
        model.MinDate = FormatDate(CalendarWeek.StartOf(studyGoalService.Today));
        model.MaxDate = FormatDate(CalendarWeek.LastSupportedDate);
    }

    private static string FormatDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
