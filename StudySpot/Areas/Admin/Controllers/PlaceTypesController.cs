using Microsoft.AspNetCore.Mvc;
using StudySpot.Services;
using StudySpot.ViewModels.Admin;
using StudySpot.ViewModels.Pagination;

namespace StudySpot.Areas.Admin.Controllers;

public class PlaceTypesController : AdminController
{
    private readonly IPlaceTypeService placeTypeService;

    public PlaceTypesController(IPlaceTypeService placeTypeService)
    {
        this.placeTypeService = placeTypeService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? page)
        => View(await placeTypeService.GetPageAsync(PaginationViewModel.ParsePage(page)));

    [HttpGet]
    public IActionResult Create() => View(new PlaceTypeFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PlaceTypeFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        if (await placeTypeService.CreateAsync(model) == PlaceTypeChangeResult.DuplicateName)
        {
            AddDuplicateNameError();

            return View(model);
        }

        TempData["SuccessMessage"] = "The place type was added.";

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var model = await placeTypeService.GetForEditAsync(id);

        if (model == null)
        {
            return NotFound();
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromRoute] int id, PlaceTypeFormViewModel model)
    {
        if (await placeTypeService.GetForEditAsync(id) == null)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await placeTypeService.UpdateAsync(id, model);

        if (result == PlaceTypeChangeResult.NotFound)
        {
            return NotFound();
        }

        if (result == PlaceTypeChangeResult.DuplicateName)
        {
            AddDuplicateNameError();

            return View(model);
        }

        TempData["SuccessMessage"] = "The place type was updated.";

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var model = await placeTypeService.GetForDeleteAsync(id);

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
        var result = await placeTypeService.DeleteAsync(id);

        if (result == PlaceTypeChangeResult.NotFound)
        {
            return NotFound();
        }

        if (result is PlaceTypeChangeResult.InUse or PlaceTypeChangeResult.LastType)
        {
            // The confirmation page explains why the type cannot be deleted.
            return await Delete(id);
        }

        TempData["SuccessMessage"] = "The place type was deleted.";

        return RedirectToAction(nameof(Index));
    }

    private void AddDuplicateNameError()
        => ModelState.AddModelError(nameof(PlaceTypeFormViewModel.Name), "A place type with this name already exists.");
}
