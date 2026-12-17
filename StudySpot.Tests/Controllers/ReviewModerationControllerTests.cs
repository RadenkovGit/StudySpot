using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Areas.Admin.Controllers;

namespace StudySpot.Tests.Controllers;

[TestFixture]
[Category("Unit")]
public class ReviewModerationControllerTests
{
    private static readonly Type Controller = typeof(ReviewReportsController);

    [Test]
    public void TheControllerOfTheArea_IsNotTheControllerOfThePublicPages()
    {
        var publicController = typeof(StudySpot.Controllers.ReviewReportsController);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Controller, Is.Not.EqualTo(publicController));
            Assert.That(Controller.IsAssignableTo(typeof(AdminController)), Is.True);
            Assert.That(publicController.IsAssignableTo(typeof(AdminController)), Is.False);
            Assert.That(Controller.GetCustomAttribute<AreaAttribute>(inherit: true)?.RouteValue, Is.EqualTo("Admin"));
            Assert.That(publicController.GetCustomAttribute<AreaAttribute>(inherit: true), Is.Null);
        }
    }

    // A change is made by a POST with a token, never by a GET.
    [Test]
    public void OnlyThePostActions_ChangeDataAndEachOfThemChecksTheToken()
    {
        var actions = Controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(actions.Select(a => a.Name), Is.EquivalentTo(new[]
            {
                "Index", "Details", "Dismiss", "DismissConfirmed", "Delete", "DeleteConfirmed"
            }));

            foreach (var action in actions)
            {
                var isPost = action.GetCustomAttribute<HttpPostAttribute>() != null;
                var isGet = action.GetCustomAttribute<HttpGetAttribute>() != null;
                var hasToken = action.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>() != null;

                Assert.That(isPost != isGet, Is.True, action.Name);
                Assert.That(hasToken, Is.EqualTo(isPost), action.Name);
                Assert.That(action.Name.EndsWith("Confirmed"), Is.EqualTo(isPost), action.Name);
            }
        }
    }
}
