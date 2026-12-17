using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Common;

namespace StudySpot.Areas.Admin.Controllers;

// The base of the controllers of the area. It carries the area name and the role check for all of them.
[Area("Admin")]
[Authorize(Roles = RoleConstants.Administrator)]
public abstract class AdminController : Controller
{
}
