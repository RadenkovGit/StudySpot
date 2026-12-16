using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using StudySpot.Controllers;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.Tests.Controllers;

[TestFixture]
[Category("Unit")]
public class StudySessionsControllerTests
{
    private const string UserId = "user-a";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);

    private StubStudySessionService service = null!;
    private StudySessionsController controller = null!;

    [SetUp]
    public void SetUp()
    {
        service = new StubStudySessionService();

        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, UserId) }, "Test");
        controller = new StudySessionsController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            },
            TempData = new TempDataDictionary(new DefaultHttpContext(), new EmptyTempDataProvider())
        };
    }

    [TearDown]
    public void TearDown() => controller.Dispose();

    private static IEnumerable<DateOnly> AllowedDates()
    {
        yield return SessionMinDate;
        yield return SessionMinDate.AddDays(1);
        yield return Today;
    }

    [TestCaseSource(nameof(AllowedDates))]
    public async Task Create_WithAllowedDate_SavesAndRedirectsToThePlace(DateOnly date)
    {
        var result = await controller.Create(Form(date));

        var redirect = result as RedirectToActionResult;
        Assert.That(redirect, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(redirect.ControllerName, Is.EqualTo("StudyPlaces"));
            Assert.That(redirect.ActionName, Is.EqualTo("Details"));
            Assert.That(service.Created.Select(m => m.Date), Is.EqualTo(new DateOnly?[] { date }));
            Assert.That(service.CreatedFor, Is.EqualTo(UserId));
            Assert.That(controller.TempData["SuccessMessage"], Is.Not.Null);
        }
    }

    private static IEnumerable<TestCaseData> RejectedDates()
    {
        yield return new TestCaseData(DateOnly.MinValue, "The date cannot be before 2000-01-01.");
        yield return new TestCaseData(SessionMinDate.AddDays(-1), "The date cannot be before 2000-01-01.");
        yield return new TestCaseData(Today.AddDays(1), "The date cannot be in the future.");
        yield return new TestCaseData(DateOnly.MaxValue, "The date cannot be in the future.");
    }

    [TestCaseSource(nameof(RejectedDates))]
    public async Task Create_WithDateOutsideTheRange_ShowsTheFormAgain(DateOnly date, string message)
    {
        var result = await controller.Create(Form(date));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.TypeOf<ViewResult>());
            Assert.That(Errors(nameof(StudySessionFormViewModel.Date)), Is.EqualTo(new[] { message }));
            Assert.That(service.Created, Is.Empty);
        }
    }

    [Test]
    public async Task Create_WithoutDate_AddsNoRangeError()
    {
        // The missing value is reported by the Required attribute during model binding.
        await controller.Create(Form(null));

        Assert.That(Errors(nameof(StudySessionFormViewModel.Date)), Is.Empty);
    }

    [Test]
    public async Task Create_WithUnknownPlace_ShowsTheFormAgain()
    {
        var model = Form(Today);
        model.StudyPlaceId = 999;

        var result = await controller.Create(model);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.TypeOf<ViewResult>());
            Assert.That(Errors(nameof(StudySessionFormViewModel.StudyPlaceId)), Is.Not.Empty);
            Assert.That(service.Created, Is.Empty);
        }
    }

    [Test]
    public async Task Create_WhenThePlaceDisappearsWhileSaving_ShowsTheFormAgain()
    {
        service.PlaceDisappears = true;

        var result = await controller.Create(Form(Today));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.TypeOf<ViewResult>());
            Assert.That(Errors(nameof(StudySessionFormViewModel.StudyPlaceId)), Is.Not.Empty);
            Assert.That(controller.TempData["SuccessMessage"], Is.Null);
        }
    }

    [Test]
    public async Task Create_WithInvalidModelState_ReloadsTheFormData()
    {
        controller.ModelState.AddModelError(nameof(StudySessionFormViewModel.DurationMinutes), "Invalid");

        var result = await controller.Create(Form(Today));

        var model = (result as ViewResult)?.Model as StudySessionFormViewModel;
        Assert.That(model, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.Places.Select(p => p.Text), Is.EqualTo(new[] { "Atrium" }));
            Assert.That(model.MinDate, Is.EqualTo("2000-01-01"));
            Assert.That(model.MaxDate, Is.EqualTo(Today.ToString("yyyy-MM-dd")));
            Assert.That(service.Created, Is.Empty);
        }
    }

    [Test]
    public async Task CreateForm_SetsTheDateLimitsAndDefaultsToToday()
    {
        var result = await controller.Create(StubStudySessionService.ExistingPlaceId);

        var model = (result as ViewResult)?.Model as StudySessionFormViewModel;
        Assert.That(model, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.StudyPlaceId, Is.EqualTo(StubStudySessionService.ExistingPlaceId));
            Assert.That(model.Date, Is.EqualTo(Today));
            Assert.That(model.MinDate, Is.EqualTo("2000-01-01"));
            Assert.That(model.MaxDate, Is.EqualTo(Today.ToString("yyyy-MM-dd")));
        }
    }

    [Test]
    public async Task CreateForm_ForUnknownPlace_ReturnsNotFound()
    {
        var result = await controller.Create(999);

        Assert.That(result, Is.TypeOf<NotFoundResult>());
    }

    [Test]
    public async Task Edit_WithValidValues_SavesUnderTheRouteIdAndReturnsToTheHistory()
    {
        var result = await controller.Edit(StubStudySessionService.ExistingSessionId, EditForm(Today), "1", null, null, null, "4");

        var redirect = result as RedirectToActionResult;
        Assert.That(redirect, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(redirect.ActionName, Is.EqualTo("Index"));
            Assert.That(redirect.ControllerName, Is.Null);
            Assert.That(redirect.RouteValues!["placeId"], Is.EqualTo("1"));
            Assert.That(redirect.RouteValues["page"], Is.EqualTo("4"));
            Assert.That(service.Updated.Select(m => m.Id), Is.EqualTo(new[] { StubStudySessionService.ExistingSessionId }));
            Assert.That(controller.TempData["SuccessMessage"], Is.EqualTo("The study session was updated."));
        }
    }

    [TestCaseSource(nameof(RejectedDates))]
    public async Task Edit_WithDateOutsideTheRange_ShowsTheFormAgain(DateOnly date, string message)
    {
        var result = await controller.Edit(StubStudySessionService.ExistingSessionId, EditForm(date), null, null, null, null, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.TypeOf<ViewResult>());
            Assert.That(Errors(nameof(StudySessionFormViewModel.Date)), Is.EqualTo(new[] { message }));
            Assert.That(service.Updated, Is.Empty);
        }
    }

    [Test]
    public async Task Edit_OfAMissingSession_ReturnsNotFoundBeforeValidating()
    {
        var result = await controller.Edit(999, EditForm(Today.AddDays(1)), null, null, null, null, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.TypeOf<NotFoundResult>());
            Assert.That(service.Updated, Is.Empty);
        }
    }

    [Test]
    public async Task Edit_WhenTheSessionDisappearsWhileSaving_ReturnsNotFound()
    {
        service.UpdateResult = StudySessionChangeResult.NotFound;

        var result = await controller.Edit(StubStudySessionService.ExistingSessionId, EditForm(Today), null, null, null, null, null);

        Assert.That(result, Is.TypeOf<NotFoundResult>());
    }

    [Test]
    public async Task Edit_WhenThePlaceDisappearsWhileSaving_ShowsTheFormAgain()
    {
        service.UpdateResult = StudySessionChangeResult.PlaceUnavailable;

        var result = await controller.Edit(StubStudySessionService.ExistingSessionId, EditForm(Today), null, null, null, null, "2");

        var model = (result as ViewResult)?.Model as StudySessionEditViewModel;
        Assert.That(model, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.Places.Select(p => p.Text), Is.EqualTo(new[] { "Atrium" }));
            Assert.That(Errors(nameof(StudySessionFormViewModel.StudyPlaceId)), Is.Not.Empty);
            Assert.That(((Dictionary<string, string>)controller.ViewData["HistoryRoute"]!)["page"], Is.EqualTo("2"));
            Assert.That(controller.TempData["SuccessMessage"], Is.Null);
        }
    }

    private static StudySessionEditViewModel EditForm(DateOnly date) => new()
    {
        StudyPlaceId = StubStudySessionService.ExistingPlaceId,
        Date = date,
        DurationMinutes = 60
    };

    private static StudySessionFormViewModel Form(DateOnly? date) => new()
    {
        StudyPlaceId = StubStudySessionService.ExistingPlaceId,
        Date = date,
        DurationMinutes = 60
    };

    private IEnumerable<string> Errors(string key)
        => controller.ModelState.TryGetValue(key, out var entry)
            ? entry.Errors.Select(e => e.ErrorMessage)
            : Enumerable.Empty<string>();

    private sealed class EmptyTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();

        public void SaveTempData(HttpContext context, IDictionary<string, object> values)
        {
        }
    }
}
