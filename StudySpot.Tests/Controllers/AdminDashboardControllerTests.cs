using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Areas.Admin.Controllers;
using StudySpot.Common;
using StudySpot.Services;
using StudySpot.ViewModels.Admin;

namespace StudySpot.Tests.Controllers;

[TestFixture]
[Category("Unit")]
public class AdminDashboardControllerTests
{
    [Test]
    public async Task Index_ShowsTheTotalsOfTheService()
    {
        var totals = new AdminDashboardViewModel { UsersCount = 3 };
        using var controller = new DashboardController(new StubAdminDashboardService(totals));

        var result = await controller.Index() as ViewResult;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.ViewName, Is.Null);
            Assert.That(result.Model, Is.SameAs(totals));
        }
    }

    [Test]
    public void TheBaseController_AllowsAdministratorsOnly()
    {
        var area = typeof(AdminController).GetCustomAttribute<AreaAttribute>();
        var authorize = typeof(AdminController).GetCustomAttribute<AuthorizeAttribute>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(typeof(AdminController).IsAbstract, Is.True);
            Assert.That(area?.RouteValue, Is.EqualTo("Admin"));
            Assert.That(authorize?.Roles, Is.EqualTo(RoleConstants.Administrator));
        }
    }

    // A controller added to the area later must not forget the base class or open an action to everyone.
    [Test]
    public void EveryControllerOfTheArea_IsProtected()
    {
        var controllers = typeof(AdminController).Assembly.GetTypes()
            .Where(t => !t.IsAbstract
                && t.IsAssignableTo(typeof(ControllerBase))
                && t.Namespace!.StartsWith("StudySpot.Areas.Admin", StringComparison.Ordinal))
            .ToList();

        Assert.That(controllers, Does.Contain(typeof(DashboardController)));
        using (Assert.EnterMultipleScope())
        {
            foreach (var controller in controllers)
            {
                Assert.That(controller.IsAssignableTo(typeof(AdminController)), Is.True, controller.Name);
                Assert.That(controller.GetCustomAttribute<AllowAnonymousAttribute>(), Is.Null, controller.Name);
                Assert.That(
                    controller.GetMethods().Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null),
                    Is.Empty,
                    controller.Name);
            }
        }
    }

    private sealed class StubAdminDashboardService(AdminDashboardViewModel totals) : IAdminDashboardService
    {
        public Task<AdminDashboardViewModel> GetAsync() => Task.FromResult(totals);
    }
}
