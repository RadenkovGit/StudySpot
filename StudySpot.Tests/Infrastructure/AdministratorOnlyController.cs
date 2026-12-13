using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Common;

namespace StudySpot.Tests.Infrastructure;

// Exists only in the tests, because the application has no page restricted to a role yet.
[Authorize(Roles = RoleConstants.Administrator)]
public class AdministratorOnlyController : Controller
{
    public IActionResult Index() => Ok();
}
