using Microsoft.AspNetCore.Mvc;
using StudySpot.Services;

namespace StudySpot.Areas.Admin.Controllers;

public class DashboardController : AdminController
{
    private readonly IAdminDashboardService adminDashboardService;

    public DashboardController(IAdminDashboardService adminDashboardService)
    {
        this.adminDashboardService = adminDashboardService;
    }

    [HttpGet]
    public async Task<IActionResult> Index() => View(await adminDashboardService.GetAsync());
}
