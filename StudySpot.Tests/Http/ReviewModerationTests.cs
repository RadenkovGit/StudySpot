using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Common;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Http;

[TestFixture]
[Category("Database")]
public class ReviewModerationTests
{
    private const string Queue = "/Admin/ReviewReports";
    private const string Gone = "That review was already removed or has no pending reports.";
    private const string Changed = "The review or its reports changed while you were deciding. Nothing was done.";
    private const string NotSame = "The review or its reports are not the same as when you looked at them.";
    private const string Dismissed = "The reports were dismissed. The review stays visible.";
    private const string Deleted = "The review and its reports were deleted.";

    private static readonly DateTime Noon = new(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient admin = null!;
    private HttpClient member = null!;
    private HttpClient author = null!;
    private HttpClient reporter = null!;
    private Dictionary<string, string> ids = null!;

    private int place;
    private int review;

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication();
        (ids, place, review) = await ArrangeAsync(application);

        anonymous = application.CreateAnonymousClient();
        admin = await application.CreateClientForAsync("admin");
        member = await application.CreateClientForAsync("anna");
        author = await application.CreateClientForAsync("boris");
        reporter = await application.CreateClientForAsync("carla");
    }

    [TearDown]
    public void TearDown()
    {
        anonymous.Dispose();
        admin.Dispose();
        member.Dispose();
        author.Dispose();
        reporter.Dispose();
        application.Dispose();
    }

    [Test]
    public async Task TheDashboard_CountsReviewsAndNotReports_AndLinksToTheQueue()
    {
        var empty = await admin.GetStringAsync("/Admin");

        await AddReportAsync(review, "carla");
        await AddReportAsync(review, "dora");
        await AddReportAsync(review, "anna");
        var second = await AddReviewAsync(place, "erin", "Too dark.", 2);
        await AddReportAsync(second, "carla");

        var page = await admin.GetStringAsync("/Admin");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Row(empty, "Reviews with pending reports"), Is.EqualTo("0"));
            Assert.That(Row(page, "Reviews with pending reports"), Is.EqualTo("2"));
            Assert.That(Row(page, "Reviews"), Is.EqualTo("2"));
            Assert.That(page, Does.Contain($"href=\"{Queue}\">Review reports</a>"));
            Assert.That(page, Does.Contain("href=\"/Admin/PlaceTypes\">Manage place types</a>"));
        }
    }

    [Test]
    public async Task TheQueue_IsEmptyWithoutReports()
    {
        var page = await admin.GetStringAsync(Queue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("There are no reported reviews to check."));
            Assert.That(page, Does.Contain("0 reviews have pending reports."));
            Assert.That(page, Does.Not.Contain("<table"));
            Assert.That(page, Does.Contain("href=\"/Admin\">Back to administration</a>"));
        }
    }

    [Test]
    public async Task TheQueue_ShowsOneRowForEveryReportedReview_WithoutPrivateInformation()
    {
        var second = await AddReviewAsync(place, "erin", "Too dark.", 2);
        await AddReviewAsync(place, "dora", "Never reported.", 5);
        await AddReportAsync(review, "carla", at: Noon.AddMinutes(1));
        await AddReportAsync(review, "anna", at: Noon.AddMinutes(9));
        await AddReportAsync(second, "carla", at: Noon.AddMinutes(5));

        var page = await admin.GetStringAsync(Queue);

        var rows = Rows(page);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("2 reviews have pending reports."));
            Assert.That(rows, Has.Count.EqualTo(2));
            Assert.That(rows[0], Does.Contain("Shared hall").And.Contain("4 / 5").And.Contain("Lovely windows."));
            Assert.That(Cells(rows[0])[3], Is.EqualTo("2"));
            Assert.That(rows[1], Does.Contain("Too dark.").And.Contain("2 / 5"));
            Assert.That(Cells(rows[1])[3], Is.EqualTo("1"));
            Assert.That(page, Does.Contain($"href=\"{Queue}/Details/{review}\"").And.Contain($"href=\"{Queue}/Details/{second}\""));
            Assert.That(page, Does.Not.Contain("Never reported."));
            Assert.That(page, Does.Not.Contain("boris").And.Not.Contain("carla").And.Not.Contain("erin"));
            foreach (var id in ids.Where(user => user.Key != "admin").Select(user => user.Value))
            {
                Assert.That(page, Does.Not.Contain(id));
            }
        }
    }

    [Test]
    public async Task TheQueue_ShowsTheLatestReportsFirst_AndAShortPreviewOfLongComments()
    {
        var longComment = new string('x', 130) + " end";
        var older = await AddReviewAsync(place, "erin", longComment, 3);
        await AddReportAsync(review, "carla", at: Noon);
        await AddReportAsync(older, "carla", at: Noon.AddHours(2));

        var page = await admin.GetStringAsync(Queue);

        var rows = Rows(page).Select(WebUtility.HtmlDecode).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows[0], Does.Contain(new string('x', 100) + "…").And.Not.Contain(new string('x', 101)));
            Assert.That(rows[0], Does.Not.Contain(" end"));
            Assert.That(rows[1], Does.Contain("Lovely windows."));
        }
    }

    [Test]
    public async Task TheQueue_ShowsTenReviewsOnAPage_AndKeepsThePageOnTheWayToTheDetails()
    {
        for (var number = 1; number <= 11; number++)
        {
            var added = await AddReviewAsync(place, $"user{number}", $"Review number {number}.", 3);
            await AddReportAsync(added, "carla", at: Noon.AddMinutes(number));
        }

        await AddReportAsync(review, "carla", at: Noon.AddMinutes(-1));

        var first = await admin.GetStringAsync(Queue);
        var second = await admin.GetStringAsync($"{Queue}?page=2");
        var beyond = await admin.GetStringAsync($"{Queue}?page=99");
        var invalid = await admin.GetStringAsync($"{Queue}?page=abc");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rows(first), Has.Count.EqualTo(10));
            Assert.That(Rows(second), Has.Count.EqualTo(2));
            Assert.That(first, Does.Contain($"href=\"{Queue}?page=2\"").And.Not.Contain("listPage"));
            Assert.That(second, Does.Contain($"href=\"{Queue}?page=1\""));
            Assert.That(second, Does.Contain($"href=\"{Queue}/Details/{review}?listPage=2\""));
            Assert.That(Rows(beyond), Has.Count.EqualTo(2));
            Assert.That(Rows(invalid), Has.Count.EqualTo(10));
            Assert.That(first, Does.Contain("12 reviews have pending reports."));
            Assert.That(Rows(second)[1], Does.Contain("Lovely windows."));
        }
    }

    [Test]
    public async Task TheDetails_ShowTheReviewAndEveryReportNewestFirst()
    {
        await AddReportAsync(review, "carla", ReviewReportReason.Spam, "Sells <b>pizza</b>.", Noon.AddMinutes(1));
        await AddReportAsync(review, "dora", ReviewReportReason.Misleading, null, Noon.AddMinutes(30));
        await AddReportAsync(review, "anna", ReviewReportReason.Other, "Line one\nLine two", Noon.AddMinutes(10));

        var page = await admin.GetStringAsync($"{Queue}/Details/{review}");

        var rows = Rows(page);
        var last = (await StoredReportsAsync()).Max(r => r.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain($"href=\"/StudyPlaces/Details/{place}#reviews\">Shared hall</a>"));
            Assert.That(page, Does.Contain("4 / 5").And.Contain("Lovely windows."));
            Assert.That(Regex.Match(page, "Pending reports</dt>\\s*<dd[^>]*>(\\d+)</dd>").Groups[1].Value, Is.EqualTo("3"));
            Assert.That(rows.Select(r => Cells(r)[0]), Is.EqualTo(new[] { "Misleading information", "Other", "Spam or advertising" }));
            Assert.That(Cells(rows[2])[1], Is.EqualTo("Sells &lt;b&gt;pizza&lt;/b&gt;."));
            Assert.That(page, Does.Not.Contain("<b>pizza</b>"));
            Assert.That(page, Does.Not.Contain("was edited after"));
            Assert.That(page, Does.Contain(">Dismiss reports</a>").And.Contain(">Delete review</a>"));
            Assert.That(LinkOf(page, "Dismiss", review), Does.StartWith($"{Queue}/Dismiss/{review}?").And.Contain("SeenReportsCount=3")
                .And.Contain($"SeenLastReportId={last}").And.Contain("SeenModifiedTicks=0"));
            Assert.That(LinkOf(page, "Delete", review), Does.StartWith($"{Queue}/Delete/{review}?").And.Contain("SeenReportsCount=3")
                .And.Contain($"SeenLastReportId={last}").And.Contain("SeenModifiedTicks=0"));
            Assert.That(page, Does.Contain($"href=\"{Queue}\">Back to reported reviews</a>"));
        }
    }

    [Test]
    public async Task TheDetails_NameNeitherTheAuthorNorTheReporters()
    {
        await AddReportAsync(review, "carla");

        var page = await admin.GetStringAsync($"{Queue}/Details/{review}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Not.Contain("boris").And.Not.Contain("carla"));
            Assert.That(page, Does.Not.Contain("PasswordHash").And.Not.Contain("SecurityStamp"));
            foreach (var id in ids.Where(user => user.Key != "admin").Select(user => user.Value))
            {
                Assert.That(page, Does.Not.Contain(id));
            }
        }
    }

    [Test]
    public async Task TheDetails_MarkTheReportsMadeBeforeTheReviewWasEdited()
    {
        await AddReportAsync(review, "carla", at: Noon);
        using (var edit = await PostAsync(
            author, $"/Reviews/Edit/{review}", "/Reviews/Edit/" + review, new() { ["Rating"] = "5", ["Comment"] = "Changed my words." }))
        {
            Assert.That(edit.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        await AddReportAsync(review, "dora", at: DateTime.UtcNow.AddMinutes(5));

        var page = await admin.GetStringAsync($"{Queue}/Details/{review}");

        var rows = Rows(page);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("The review was edited after some of these reports were made."));
            Assert.That(page, Does.Contain("Last edited"));
            Assert.That(page, Does.Contain("5 / 5").And.Contain("Changed my words."));
            Assert.That(rows[0], Does.Not.Contain("Before the edit"));
            Assert.That(rows[1], Does.Contain("Before the edit"));
        }
    }

    [Test]
    public async Task TheReports_AreShownTenOnAPage_AndTheLinksKeepTheReviewAndTheListPage()
    {
        for (var number = 1; number <= 11; number++)
        {
            await AddReportAsync(review, $"user{number}", at: Noon.AddMinutes(number));
        }

        var first = await admin.GetStringAsync($"{Queue}/Details/{review}?listPage=3");
        var second = await admin.GetStringAsync($"{Queue}/Details/{review}?listPage=3&page=2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rows(first), Has.Count.EqualTo(10));
            Assert.That(Rows(second), Has.Count.EqualTo(1));
            Assert.That(first, Does.Contain($"{Queue}/Details/{review}?page=2&amp;listPage=3").Or.Contain($"{Queue}/Details/{review}?listPage=3&amp;page=2"));
            Assert.That(second, Does.Contain($"href=\"{Queue}?page=3\">Back to reported reviews</a>"));
            Assert.That(LinkOf(second, "Dismiss", review), Does.Contain("listPage=3"));
            Assert.That(LinkOf(second, "Delete", review), Does.Contain("listPage=3"));
        }
    }

    [Test]
    public async Task TheCommentsAndTheDetailsOfUsers_AreEncodedEverywhere()
    {
        var markup = "<script>alert('x')</script> \"quoted\" & <img src=x onerror=alert(1)>";
        var unicode = "Zażółć gęślą jaźń 😀 日本語";
        var wordless = new string('W', 400);
        var tricky = await AddReviewAsync(place, "erin", markup, 3);
        var unusual = await AddReviewAsync(place, "dora", unicode + " " + wordless, 3);
        await AddReportAsync(tricky, "carla", ReviewReportReason.Other, markup);
        await AddReportAsync(unusual, "carla", ReviewReportReason.Other, unicode);

        var pages = new[]
        {
            await admin.GetStringAsync(Queue),
            await admin.GetStringAsync($"{Queue}/Details/{tricky}"),
            await PageAsync(admin, "Dismiss", tricky),
            await PageAsync(admin, "Delete", tricky),
            await admin.GetStringAsync($"{Queue}/Details/{unusual}")
        };

        using (Assert.EnterMultipleScope())
        {
            foreach (var page in pages)
            {
                Assert.That(page, Does.Not.Contain("<script>alert").And.Not.Contain("<img src=x"));
            }

            Assert.That(pages[1], Does.Contain("&lt;script&gt;alert(&#x27;x&#x27;)&lt;/script&gt;"));
            Assert.That(WebUtility.HtmlDecode(pages[4]), Does.Contain(unicode).And.Contain(wordless));
            Assert.That(pages[4], Does.Contain("text-break"));
        }
    }

    [TestCase("9999")]
    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("abc")]
    public async Task MissingAndInvalidIds_AreNotFound(string id)
    {
        await AddReportAsync(review, "carla");

        using var details = await admin.GetAsync($"{Queue}/Details/{id}");
        using var dismiss = await admin.GetAsync($"{Queue}/Dismiss/{id}");
        using var delete = await admin.GetAsync($"{Queue}/Delete/{id}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(details.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(dismiss.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(await details.Content.ReadAsStringAsync(), Does.Not.Contain("Exception"));
        }
    }

    [Test]
    public async Task AReviewWithoutReports_HasNoPagesToModerateIt()
    {
        using var details = await admin.GetAsync($"{Queue}/Details/{review}");
        using var dismiss = await admin.GetAsync($"{Queue}/Dismiss/{review}");
        using var delete = await admin.GetAsync($"{Queue}/Delete/{review}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(details.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(dismiss.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
    }

    [Test]
    public async Task TheConfirmationPages_ExplainWhatWillHappen_WithoutChangingAnything()
    {
        await AddReportAsync(review, "carla");
        await AddReportAsync(review, "dora");

        var dismiss = await PageAsync(admin, "Dismiss", review);
        var delete = await PageAsync(admin, "Delete", review);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(dismiss, Does.Contain("Dismiss all 2 pending reports of this review?"));
            Assert.That(dismiss, Does.Contain("The review stays visible and its rating does not change."));
            Assert.That(dismiss, Does.Contain("Lovely windows."));
            Assert.That(dismiss, Does.Contain(">Dismiss reports</button>").And.Contain($"href=\"{Queue}/Details/{review}\">Cancel</a>"));
            Assert.That(delete, Does.Contain("The review and its 2 pending reports are removed for good."));
            Assert.That(delete, Does.Contain("btn btn-danger\">Delete review</button>"));
            Assert.That(delete, Does.Contain($"action=\"{Queue}/Delete/{review}\""));
            Assert.That(Hidden(delete), Has.Count.EqualTo(4));
            Assert.That((await StoredReportsAsync()), Has.Count.EqualTo(2));
            Assert.That((await StoredReviewsAsync()), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task Dismissing_RemovesTheReportsAndKeepsTheReviewVisibleWithTheSameRating()
    {
        var second = await AddReviewAsync(place, "erin", "Too dark.", 2);
        await AddReportAsync(review, "carla");
        await AddReportAsync(review, "dora");
        await AddReportAsync(second, "carla");
        var before = await reporter.GetStringAsync($"/StudyPlaces/Details/{place}");

        using var response = await ConfirmAsync(admin, "Dismiss", review);
        var queue = await admin.GetStringAsync(Location(response));

        var after = await reporter.GetStringAsync($"/StudyPlaces/Details/{place}");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo(Queue));
            Assert.That(queue, Does.Contain(Dismissed).And.Contain("1 review has pending reports."));
            Assert.That(queue, Does.Contain("Too dark.").And.Not.Contain("Lovely windows."));
            Assert.That((await StoredReportsAsync()).Select(r => r.ReviewId), Is.EqualTo(new[] { second }));
            Assert.That(after, Does.Contain("Lovely windows.").And.Contain("<strong>3.0</strong>").And.Contain("2 reviews"));
            Assert.That(Reviews(after), Is.EqualTo(Reviews(before)));
            // Carla reported two reviews of the place and one report is left.
            Assert.That(Regex.Matches(before, "Reported</span>"), Has.Count.EqualTo(2));
            Assert.That(Regex.Matches(after, "Reported</span>"), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AfterDismissing_TheReportersAreAbleToReportTheReviewAgain()
    {
        await AddReportAsync(review, "carla", ReviewReportReason.Spam, "Old words.");
        var withReport = await reporter.GetStringAsync($"/StudyPlaces/Details/{place}");

        using var dismissed = await ConfirmAsync(admin, "Dismiss", review);
        var afterwards = await reporter.GetStringAsync($"/StudyPlaces/Details/{place}");
        using var again = await PostAsync(
            reporter, $"/ReviewReports/Create/{review}", $"/ReviewReports/Create/{review}",
            new() { ["Reason"] = "2", ["Details"] = "Again." });

        var queue = await admin.GetStringAsync(Queue);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(withReport, Does.Contain("Reported</span>"));
            Assert.That(afterwards, Does.Not.Contain("Reported</span>").And.Contain($"/ReviewReports/Create/{review}"));
            Assert.That(Location(again), Is.EqualTo($"/StudyPlaces/Details/{place}#reviews"));
            Assert.That(queue, Does.Contain("1 review has pending reports."));
            Assert.That((await StoredReportsAsync()).Select(r => r.Details), Is.EqualTo(new[] { "Again." }));
        }
    }

    [Test]
    public async Task Deleting_RemovesTheReviewWithItsReports_AndTheRatingAndTheCountFollow()
    {
        var second = await AddReviewAsync(place, "erin", "Too dark.", 2);
        var third = await AddReviewAsync(place, "dora", "Fine.", 3);
        var otherPlace = await AddPlaceAsync("Cafe", "anna");
        var elsewhere = await AddReviewAsync(otherPlace, "boris", "Great coffee.", 5);
        await AddReportAsync(review, "carla");
        await AddReportAsync(review, "dora");
        await AddReportAsync(second, "carla");
        await AddReportAsync(elsewhere, "carla");
        var before = await reporter.GetStringAsync($"/StudyPlaces/Details/{place}");
        Assert.That(before, Does.Contain("<strong>3.0</strong>").And.Contain("3 reviews"));

        using var response = await ConfirmAsync(admin, "Delete", review);
        var queue = await admin.GetStringAsync(Location(response));

        var after = await reporter.GetStringAsync($"/StudyPlaces/Details/{place}");
        var places = await anonymous.GetStringAsync("/StudyPlaces");
        var kept = await StoredReviewsAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo(Queue));
            Assert.That(queue, Does.Contain(Deleted).And.Contain("2 reviews have pending reports."));
            Assert.That(after, Does.Not.Contain("Lovely windows."));
            Assert.That(after, Does.Contain("<strong>2.5</strong>").And.Contain("2 reviews"));
            Assert.That(places, Does.Contain("2.5 / 5 (2)").And.Contain("5.0 / 5 (1)"));
            Assert.That(kept.Select(r => r.Id), Is.EquivalentTo(new[] { second, third, elsewhere }));
            Assert.That((await StoredReportsAsync()).Select(r => r.ReviewId), Is.EquivalentTo(new[] { second, elsewhere }));
            Assert.That(await PlaceExistsAsync(place), Is.True);
            Assert.That(await PlaceExistsAsync(otherPlace), Is.True);
        }
    }

    [Test]
    public async Task DeletingTheLastReview_ReturnsThePlaceToTheStateWithoutReviews()
    {
        await AddReportAsync(review, "carla");

        using var response = await ConfirmAsync(admin, "Delete", review);

        var page = await anonymous.GetStringAsync($"/StudyPlaces/Details/{place}");
        var places = await anonymous.GetStringAsync("/StudyPlaces");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("This place has no reviews yet."));
            Assert.That(places, Does.Contain("Shared hall").And.Not.Contain("/ 5 ("));
            Assert.That(await StoredReviewsAsync(), Is.Empty);
            Assert.That(await PlaceExistsAsync(place), Is.True);
        }
    }

    [Test]
    public async Task AReviewWithoutReports_CanNotBeDeletedWithASuppliedId()
    {
        var other = await AddReviewAsync(place, "erin", "Too dark.", 2);
        await AddReportAsync(other, "carla");
        var seenOnOther = Hidden(await PageAsync(admin, "Delete", other));

        using var response = await admin.PostAsync($"{Queue}/Delete/{review}", new FormUrlEncodedContent(seenOnOther));
        var page = await admin.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo(Queue));
            Assert.That(page, Does.Contain(Gone));
            Assert.That((await StoredReviewsAsync()).Select(r => r.Id), Is.EquivalentTo(new[] { review, other }));
        }
    }

    [Test]
    public async Task APostWithoutTheToken_ChangesNothing()
    {
        await AddReportAsync(review, "carla");
        var seen = Hidden(await PageAsync(admin, "Delete", review));
        seen.Remove("__RequestVerificationToken");

        using var dismiss = await admin.PostAsync($"{Queue}/Dismiss/{review}", new FormUrlEncodedContent(seen));
        using var delete = await admin.PostAsync($"{Queue}/Delete/{review}", new FormUrlEncodedContent(seen));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(dismiss.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task TheRouteDecidesWhichReview_AndTheOtherSubmittedFieldsAreIgnored()
    {
        var other = await AddReviewAsync(place, "erin", "Too dark.", 2);
        await AddReportAsync(review, "carla");
        await AddReportAsync(other, "carla");
        var fields = Hidden(await PageAsync(admin, "Delete", review));
        fields["id"] = other.ToString();
        fields["Id"] = other.ToString();
        fields["ReviewId"] = other.ToString();
        fields["StudyPlaceId"] = "99";
        fields["Rating"] = "1";
        fields["Comment"] = "Overwritten";
        fields["ReportsCount"] = "7";
        fields["ReporterId"] = ids["carla"];
        fields["returnUrl"] = "https://evil.example/";

        using var response = await admin.PostAsync($"{Queue}/Delete/{review}", new FormUrlEncodedContent(fields));

        var kept = (await StoredReviewsAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo(Queue));
            Assert.That((kept.Id, kept.Rating, kept.Comment), Is.EqualTo((other, 2, "Too dark.")));
            Assert.That((await StoredReportsAsync()).Select(r => r.ReviewId), Is.EqualTo(new[] { other }));
        }
    }

    [Test]
    public async Task ARequestThatCameTooLate_SaysSoAndChangesNothingMore()
    {
        await AddReportAsync(review, "carla");
        var fields = Hidden(await PageAsync(admin, "Dismiss", review));
        using var first = await admin.PostAsync($"{Queue}/Dismiss/{review}", new FormUrlEncodedContent(fields));

        using var late = await admin.PostAsync($"{Queue}/Dismiss/{review}", new FormUrlEncodedContent(fields));
        using var lateDelete = await admin.PostAsync($"{Queue}/Delete/{review}", new FormUrlEncodedContent(fields));
        var page = await admin.GetStringAsync(Location(lateDelete));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(late), Is.EqualTo(Queue));
            Assert.That(Location(lateDelete), Is.EqualTo(Queue));
            Assert.That(page, Does.Contain(Gone));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task ANewReportAfterTheAdministratorLooked_IsNotDismissedWithoutBeingSeen()
    {
        await AddReportAsync(review, "carla");
        var fields = Hidden(await PageAsync(admin, "Dismiss", review));
        await AddReportAsync(review, "dora", ReviewReportReason.Offensive, "Brand new.");

        using var response = await admin.PostAsync($"{Queue}/Dismiss/{review}", new FormUrlEncodedContent(fields));
        var details = await admin.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"{Queue}/Details/{review}"));
            Assert.That(details, Does.Contain(Changed).And.Contain("Brand new."));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(2));
        }

        using var second = await ConfirmAsync(admin, "Dismiss", review);
        Assert.That(await StoredReportsAsync(), Is.Empty);
    }

    [TestCase("Dismiss")]
    [TestCase("Delete")]
    public async Task ANewReportBetweenTheDetailsAndTheConfirmation_IsNotHiddenInANewSnapshot(string action)
    {
        await AddReportAsync(review, "carla");
        var details = await admin.GetStringAsync($"{Queue}/Details/{review}");
        await AddReportAsync(review, "dora", ReviewReportReason.Offensive, "Brand new.");

        using var response = await admin.GetAsync(LinkOf(details, action, review));
        var shown = await admin.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(Location(response), Is.EqualTo($"{Queue}/Details/{review}"));
            Assert.That(shown, Does.Contain(NotSame).And.Contain("Brand new."));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(2));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
        }

        // From the updated details the administrator can go on with everything in sight.
        using var confirmed = await ConfirmAsync(admin, action, review);
        Assert.That(await StoredReportsAsync(), Is.Empty);
    }

    [TestCase("Dismiss")]
    [TestCase("Delete")]
    public async Task AnEditBetweenTheDetailsAndTheConfirmation_SendsTheAdministratorBackToTheDetails(string action)
    {
        await AddReportAsync(review, "carla");
        var details = await admin.GetStringAsync($"{Queue}/Details/{review}");
        using (var edit = await PostAsync(
            author, $"/Reviews/Edit/{review}", $"/Reviews/Edit/{review}", new() { ["Rating"] = "5", ["Comment"] = "Corrected, sorry." }))
        {
            Assert.That(edit.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        using var response = await admin.GetAsync(LinkOf(details, action, review));
        var shown = await admin.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"{Queue}/Details/{review}"));
            Assert.That(shown, Does.Contain(NotSame).And.Contain("Corrected, sorry."));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
            Assert.That((await StoredReviewsAsync()).Single().Comment, Is.EqualTo("Corrected, sorry."));
        }
    }

    [TestCase("Dismiss", "")]
    [TestCase("Delete", "")]
    [TestCase("Dismiss", "?SeenReportsCount=2&SeenLastReportId=1&SeenModifiedTicks=0")]
    [TestCase("Delete", "?SeenReportsCount=1&SeenLastReportId=999&SeenModifiedTicks=0")]
    [TestCase("Dismiss", "?SeenReportsCount=1&SeenLastReportId=1&SeenModifiedTicks=5")]
    [TestCase("Delete", "?SeenReportsCount=1")]
    [TestCase("Dismiss", "?SeenReportsCount=abc&SeenLastReportId=&SeenModifiedTicks=xyz")]
    [TestCase("Delete", "?SeenReportsCount=99999999999999999999&SeenLastReportId=-1&SeenModifiedTicks=9999999999999999999999")]
    [TestCase("Dismiss", "?SeenReportsCount=0&SeenLastReportId=0&SeenModifiedTicks=0")]
    public async Task AConfirmationWithoutTheValuesFromTheDetails_SendsTheAdministratorToTheDetails(string action, string query)
    {
        await AddReportAsync(review, "carla");

        using var response = await admin.GetAsync($"{Queue}/{action}/{review}{query}");
        var shown = await admin.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(Location(response), Is.EqualTo($"{Queue}/Details/{review}"));
            Assert.That(shown, Does.Contain(NotSame));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
        }
    }

    // An unedited review has zero ticks, so the value must be there and must be a number.
    // Null in these cases means that the field is not sent at all.
    [TestCase("Dismiss", null)]
    [TestCase("Delete", null)]
    [TestCase("Dismiss", "")]
    [TestCase("Delete", "")]
    [TestCase("Dismiss", "xyz")]
    [TestCase("Delete", "xyz")]
    [TestCase("Dismiss", "99999999999999999999")]
    [TestCase("Delete", "99999999999999999999")]
    public async Task ASnapshotWithoutAValidTimeOfEdit_IsRefusedByThePageAndTheForm(string action, string? ticks)
    {
        await AddReportAsync(review, "carla");
        var last = (await StoredReportsAsync()).Single().Id;
        var fields = Hidden(await PageAsync(admin, action, review));
        var query = $"?SeenReportsCount=1&SeenLastReportId={last}";

        if (ticks == null)
        {
            fields.Remove("SeenModifiedTicks");
        }
        else
        {
            fields["SeenModifiedTicks"] = ticks;
            query += $"&SeenModifiedTicks={ticks}";
        }

        using var page = await admin.GetAsync($"{Queue}/{action}/{review}{query}");
        using var post = await admin.PostAsync($"{Queue}/{action}/{review}", new FormUrlEncodedContent(fields));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(Location(page), Is.EqualTo($"{Queue}/Details/{review}"));
            Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(Location(post), Is.EqualTo($"{Queue}/Details/{review}"));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
        }
    }

    [TestCase("Dismiss", 1)]
    [TestCase("Delete", 0)]
    public async Task AnExplicitZeroForAReviewThatWasNeverEdited_IsAccepted(string action, int reviewsLeft)
    {
        await AddReportAsync(review, "carla");
        var last = (await StoredReportsAsync()).Single().Id;
        var url = $"{Queue}/{action}/{review}";

        using var page = await admin.GetAsync($"{url}?SeenReportsCount=1&SeenLastReportId={last}&SeenModifiedTicks=0");
        var fields = Hidden(await page.Content.ReadAsStringAsync());
        using var post = await admin.PostAsync(url, new FormUrlEncodedContent(fields));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(fields["SeenModifiedTicks"], Is.EqualTo("0"));
            Assert.That(Location(post), Is.EqualTo(Queue));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(reviewsLeft));
            Assert.That(await StoredReportsAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task ThePageOfTheListIsKept_WhenTheConfirmationSendsTheAdministratorBack()
    {
        await AddReportAsync(review, "carla");

        using var response = await admin.GetAsync($"{Queue}/Dismiss/{review}?listPage=3");

        Assert.That(Location(response), Is.EqualTo($"{Queue}/Details/{review}?listPage=3"));
    }

    [Test]
    public async Task ReviewsOfPrivatePlaces_AreNeverShownToTheModeration_EvenWhenTheRecordsAreInconsistent()
    {
        await AddReportAsync(review, "carla", ReviewReportReason.Spam, "Sells pizza.");
        var detailsBefore = await admin.GetStringAsync($"{Queue}/Details/{review}");
        var dismissLink = LinkOf(detailsBefore, "Dismiss", review);
        var deleteLink = LinkOf(detailsBefore, "Delete", review);
        var fields = Hidden(await admin.GetStringAsync(dismissLink));
        await MakePrivateAsync(place);

        var dashboard = await admin.GetStringAsync("/Admin");
        var queue = await admin.GetStringAsync(Queue);
        using var details = await admin.GetAsync($"{Queue}/Details/{review}");
        using var dismiss = await admin.GetAsync(dismissLink);
        using var delete = await admin.GetAsync(deleteLink);
        using var dismissPost = await admin.PostAsync($"{Queue}/Dismiss/{review}", new FormUrlEncodedContent(fields));
        using var deletePost = await admin.PostAsync($"{Queue}/Delete/{review}", new FormUrlEncodedContent(fields));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Row(dashboard, "Reviews with pending reports"), Is.EqualTo("0"));
            Assert.That(queue, Does.Contain("There are no reported reviews to check.").And.Not.Contain("Shared hall"));
            Assert.That(queue, Does.Not.Contain($"/Details/{review}").And.Not.Contain($"/StudyPlaces/Details/{place}"));
            Assert.That(details.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(dismiss.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(await details.Content.ReadAsStringAsync(), Does.Not.Contain("Shared hall"));
            Assert.That(Location(dismissPost), Is.EqualTo(Queue));
            Assert.That(Location(deletePost), Is.EqualTo(Queue));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task TheDashboardAndTheQueue_CountTheSameReviews_WhenOnlySomeOfThemAreOnPublicPlaces()
    {
        var privatePlace = await AddPlaceAsync("Hidden hall", "anna");
        var hidden = await AddReviewAsync(privatePlace, "carla", "Hidden review.", 3);
        await AddReportAsync(review, "carla");
        await AddReportAsync(hidden, "dora");
        await AddReportAsync(hidden, "boris");
        await MakePrivateAsync(privatePlace);

        var dashboard = await admin.GetStringAsync("/Admin");
        var queue = await admin.GetStringAsync(Queue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Row(dashboard, "Reviews with pending reports"), Is.EqualTo("1"));
            Assert.That(queue, Does.Contain("1 review has pending reports.").And.Not.Contain("Hidden hall"));
            Assert.That(Rows(queue), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AReviewEditedAfterTheAdministratorLooked_IsNotDeletedFromTheOldPage()
    {
        await AddReportAsync(review, "carla");
        var fields = Hidden(await PageAsync(admin, "Delete", review));
        using (var edit = await PostAsync(
            author, $"/Reviews/Edit/{review}", $"/Reviews/Edit/{review}", new() { ["Rating"] = "5", ["Comment"] = "Corrected, sorry." }))
        {
            Assert.That(edit.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        using var response = await admin.PostAsync($"{Queue}/Delete/{review}", new FormUrlEncodedContent(fields));
        var details = await admin.GetStringAsync(Location(response));

        var kept = (await StoredReviewsAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"{Queue}/Details/{review}"));
            Assert.That(details, Does.Contain(Changed).And.Contain("Corrected, sorry."));
            Assert.That((kept.Rating, kept.Comment), Is.EqualTo((5, "Corrected, sorry.")));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task WhenTheAuthorDeletedTheReviewMeanwhile_TheAdministratorIsToldSo()
    {
        await AddReportAsync(review, "carla");
        var fields = Hidden(await PageAsync(admin, "Dismiss", review));
        using (var removed = await PostAsync(author, $"/Reviews/Delete/{review}", $"/Reviews/Delete/{review}", new()))
        {
            Assert.That(removed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        using var response = await admin.PostAsync($"{Queue}/Dismiss/{review}", new FormUrlEncodedContent(fields));
        var page = await admin.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain(Gone));
            Assert.That(await StoredReportsAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task TheListPage_IsKeptAfterAModeration_AndTheLastPageIsUsedWhenItIsGone()
    {
        var added = new List<int>();

        for (var number = 1; number <= 11; number++)
        {
            added.Add(await AddReviewAsync(place, $"user{number}", $"Review number {number}.", 3));
            await AddReportAsync(added[^1], "carla", at: Noon.AddMinutes(number));
        }

        // The oldest report is the only one on the second page.
        var onlyOnSecond = added[0];
        var details = await admin.GetStringAsync($"{Queue}/Details/{onlyOnSecond}?listPage=2");
        var form = await PageAsync(admin, "Dismiss", onlyOnSecond, "?listPage=2");
        var cancelled = Regex.Match(form, "href=\"([^\"]*)\">Cancel</a>").Groups[1].Value;

        using var response = await admin.PostAsync($"{Queue}/Dismiss/{onlyOnSecond}?listPage=2", new FormUrlEncodedContent(Hidden(form)));
        var shown = await admin.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(LinkOf(details, "Dismiss", onlyOnSecond), Does.Contain("listPage=2"));
            Assert.That(form, Does.Contain($"action=\"{Queue}/Dismiss/{onlyOnSecond}?listPage=2\""));
            Assert.That(cancelled, Is.EqualTo($"{Queue}/Details/{onlyOnSecond}?listPage=2"));
            Assert.That(Location(response), Is.EqualTo($"{Queue}?page=2"));
            Assert.That(shown, Does.Contain(Dismissed).And.Contain("10 reviews have pending reports."));
            Assert.That(Rows(shown), Has.Count.EqualTo(10));
        }
    }

    [TestCase("abc")]
    [TestCase("-5")]
    [TestCase("1")]
    [TestCase("0")]
    [TestCase("https://evil.example/")]
    [TestCase("//evil.example/")]
    public async Task OnlyAPageNumberIsEverTakenFromTheRequest_AsTheWayBack(string listPage)
    {
        await AddReportAsync(review, "carla");
        var fields = Hidden(await PageAsync(admin, "Dismiss", review));

        using var details = await admin.GetAsync($"{Queue}/Details/{review}?listPage={Uri.EscapeDataString(listPage)}");
        var page = await details.Content.ReadAsStringAsync();
        using var response = await admin.PostAsync(
            $"{Queue}/Dismiss/{review}?listPage={Uri.EscapeDataString(listPage)}", new FormUrlEncodedContent(fields));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Not.Contain("evil.example"));
            Assert.That(page, Does.Contain($"href=\"{Queue}\">Back to reported reviews</a>"));
            Assert.That(Location(response), Is.EqualTo(Queue));
        }
    }

    [Test]
    public async Task EveryAddressOfTheModeration_SendsVisitorsToTheLoginPage()
    {
        await AddReportAsync(review, "carla");

        foreach (var url in new[] { Queue, $"{Queue}/Details/{review}", $"{Queue}/Dismiss/{review}", $"{Queue}/Delete/{review}" })
        {
            using var get = await anonymous.GetAsync(url);
            Assert.That(get.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"), url);
        }

        foreach (var url in new[] { $"{Queue}/Dismiss/{review}", $"{Queue}/Delete/{review}" })
        {
            using var post = await anonymous.PostAsync(url, new FormUrlEncodedContent(new Dictionary<string, string>()));
            Assert.That(post.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"), url);
        }

        Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task EveryAddressOfTheModeration_IsForbiddenForUsersWithoutTheRole()
    {
        await AddReportAsync(review, "carla");
        var fields = Hidden(await PageAsync(admin, "Delete", review));

        foreach (var client in new[] { member, author, reporter })
        {
            foreach (var url in new[] { Queue, $"{Queue}/Details/{review}", $"{Queue}/Dismiss/{review}", $"{Queue}/Delete/{review}" })
            {
                await AssertDeniedAsync(client, await client.GetAsync(url), url);
            }

            foreach (var url in new[] { $"{Queue}/Dismiss/{review}", $"{Queue}/Delete/{review}" })
            {
                await AssertDeniedAsync(client, await client.PostAsync(url, new FormUrlEncodedContent(fields)), url);
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task ThePublicPages_NeverShowTheModerationDataToAnyone()
    {
        await AddReportAsync(review, "carla", ReviewReportReason.Offensive, "Secret remark.");
        await AddReportAsync(review, "dora");

        var pages = new[]
        {
            await PlacePageAsync(anonymous), await PlacePageAsync(author), await PlacePageAsync(member),
            await PlacePageAsync(reporter), await PlacePageAsync(admin)
        };

        using (Assert.EnterMultipleScope())
        {
            foreach (var page in pages)
            {
                Assert.That(page, Does.Not.Contain("Secret remark.").And.Not.Contain("Offensive or abusive"));
                Assert.That(page, Does.Not.Contain("Review reports").And.Not.Contain("pending report").And.Not.Contain("/Admin/ReviewReports"));
            }

            Assert.That(pages[3], Does.Contain("Reported</span>"));
            Assert.That(pages[4], Does.Contain($"/ReviewReports/Create/{review}").And.Not.Contain("Reported</span>"));
            Assert.That(pages[1], Does.Not.Contain("Reported</span>").And.Not.Contain("/ReviewReports/Create/"));
        }
    }

    [Test]
    public async Task TheLinksOfTheQueue_StayInTheAreaAndTheLinksOfThePlaceLeaveIt()
    {
        await AddReportAsync(review, "carla");

        var queue = await admin.GetStringAsync(Queue);
        var details = await admin.GetStringAsync($"{Queue}/Details/{review}");
        var placePage = await admin.GetStringAsync($"/StudyPlaces/Details/{place}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(queue, Does.Contain($"href=\"{Queue}/Details/{review}\""));
            Assert.That(details, Does.Contain($"href=\"/StudyPlaces/Details/{place}#reviews\""));
            Assert.That(placePage, Does.Contain($"href=\"/ReviewReports/Create/{review}\""));
            Assert.That(placePage, Does.Not.Contain("/Admin/ReviewReports/Create"));
            Assert.That((await admin.GetAsync($"{Queue}/Create/{review}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That((await admin.GetAsync($"/ReviewReports/Details/{review}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
    }

    // A database in a file, so that every request has its own connection and transaction.
    [Test]
    public async Task TwoAdministratorsDeletingTheSameReview_DeleteItOnceWithoutAnError()
    {
        await WithSharedDatabaseAsync(async (shared, sharedReview) =>
        {
            using var first = await shared.CreateClientForAsync("admin");
            using var second = await shared.CreateClientForAsync("admin");
            var fields = Hidden(await PageAsync(first, "Delete", sharedReview));
            var fieldsOfSecond = Hidden(await PageAsync(second, "Delete", sharedReview));

            var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(number => Task.Run(() =>
                (number % 2 == 0 ? first : second).PostAsync(
                    $"{Queue}/Delete/{sharedReview}",
                    new FormUrlEncodedContent(number % 2 == 0 ? fields : fieldsOfSecond)))));

            Assert.That(responses.Select(r => r.StatusCode), Is.All.EqualTo(HttpStatusCode.Redirect));

            using var scope = shared.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(await context.Reviews.CountAsync(r => r.Id == sharedReview), Is.Zero);
                Assert.That(await context.ReviewReports.CountAsync(), Is.Zero);
                Assert.That(await context.StudyPlaces.CountAsync(p => p.Name == "Shared hall"), Is.EqualTo(1));
            }
        });
    }

    [Test]
    public async Task ADismissalRacingANewReport_NeverLosesTheNewReport()
    {
        await WithSharedDatabaseAsync(async (shared, sharedReview) =>
        {
            using var moderator = await shared.CreateClientForAsync("admin");
            using var user = await shared.CreateClientForAsync("carla");
            var fields = Hidden(await PageAsync(moderator, "Dismiss", sharedReview));
            var token = Hidden(await user.GetStringAsync($"/ReviewReports/Create/{sharedReview}"))["__RequestVerificationToken"];

            var dismissal = Task.Run(() => moderator.PostAsync($"{Queue}/Dismiss/{sharedReview}", new FormUrlEncodedContent(fields)));
            var report = Task.Run(() => user.PostAsync(
                $"/ReviewReports/Create/{sharedReview}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Reason"] = "1", ["Details"] = "New.", ["__RequestVerificationToken"] = token
                })));
            var responses = await Task.WhenAll(dismissal, report);

            using var scope = shared.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var reports = await context.ReviewReports.Include(r => r.Reporter).ToListAsync();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(responses.Select(r => r.StatusCode), Is.All.EqualTo(HttpStatusCode.Redirect));
                Assert.That(reports.Select(r => r.Reporter.UserName), Does.Contain("carla"));
                Assert.That(reports, Has.Count.InRange(1, 2));
                Assert.That(await context.Reviews.CountAsync(), Is.EqualTo(1));
            }
        });
    }

    [Test]
    public async Task TheAuthorEditingWhileAnAdministratorDeletes_NeverLosesTheEdit()
    {
        await WithSharedDatabaseAsync(async (shared, sharedReview) =>
        {
            using var moderator = await shared.CreateClientForAsync("admin");
            using var writer = await shared.CreateClientForAsync("boris");
            var fields = Hidden(await PageAsync(moderator, "Delete", sharedReview));
            var token = Hidden(await writer.GetStringAsync($"/Reviews/Edit/{sharedReview}"))["__RequestVerificationToken"];

            var deletion = Task.Run(() => moderator.PostAsync($"{Queue}/Delete/{sharedReview}", new FormUrlEncodedContent(fields)));
            var edit = Task.Run(() => writer.PostAsync(
                $"/Reviews/Edit/{sharedReview}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Rating"] = "5", ["Comment"] = "Edited at the wrong time.", ["__RequestVerificationToken"] = token
                })));
            var responses = await Task.WhenAll(deletion, edit);

            using var scope = shared.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var left = await context.Reviews.AsNoTracking().ToListAsync();
            // Either the review is gone with its reports, or it keeps the edit and the report that nobody dismissed.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(responses[0].StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
                // The edit finds no review at all when the deletion was first.
                Assert.That(responses[1].StatusCode, Is.AnyOf(HttpStatusCode.Redirect, HttpStatusCode.NotFound));
                Assert.That(left.Select(r => r.Comment), Is.Empty.Or.EqualTo(new[] { "Edited at the wrong time." }));
                Assert.That(await context.ReviewReports.CountAsync(), Is.EqualTo(left.Count));
            }
        });
    }

    private async Task WithSharedDatabaseAsync(Func<StudySpotApplication, int, Task> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"studyspot-{Guid.NewGuid():N}.db");

        try
        {
            using var shared = new StudySpotApplication { ConnectionString = $"Data Source={path};Foreign Keys=True" };
            var (_, _, sharedReview) = await ArrangeAsync(shared);

            using (var scope = shared.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
                var dora = await context.Users.SingleAsync(u => u.UserName == "dora");
                context.ReviewReports.Add(new ReviewReport
                {
                    ReviewId = sharedReview, ReporterId = dora.Id, Reason = ReviewReportReason.Spam, CreatedOnUtc = Noon
                });
                await context.SaveChangesAsync();
            }

            await test(shared, sharedReview);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }

    private static async Task AssertDeniedAsync(HttpClient client, HttpResponseMessage response, string url)
    {
        using (response)
        {
            using var target = await client.GetAsync(response.Headers.Location);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/AccessDenied"), url);
                Assert.That(target.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), url);
            }
        }
    }

    // A public place of anna with a review of boris. The others are users to write reviews and reports.
    private static async Task<(Dictionary<string, string> Ids, int Place, int Review)> ArrangeAsync(StudySpotApplication application)
    {
        var ids = new Dictionary<string, string>();

        using (var scope = application.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var names = new[] { "anna", "boris", "carla", "dora", "erin", "admin" }
                .Concat(Enumerable.Range(1, 12).Select(n => $"user{n}"));

            foreach (var name in names)
            {
                var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test" };
                await users.CreateAsync(user);
                ids[name] = user.Id;
            }

            await users.AddToRoleAsync((await users.FindByNameAsync("admin"))!, RoleConstants.Administrator);
        }

        var place = await AddPlaceAsync(application, ids, "Shared hall", "anna");
        var review = await AddReviewAsync(application, ids, place, "boris", "Lovely windows.", 4);

        return (ids, place, review);
    }

    private static async Task<int> AddPlaceAsync(StudySpotApplication application, Dictionary<string, string> ids, string name, string owner)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        var added = new StudyPlace { Name = name, Location = "Main Street 1", PlaceTypeId = 1, OwnerId = ids[owner], IsPublic = true };
        context.StudyPlaces.Add(added);
        await context.SaveChangesAsync();

        return added.Id;
    }

    private static async Task<int> AddReviewAsync(
        StudySpotApplication application, Dictionary<string, string> ids, int placeId, string author, string comment, int rating)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        var added = new Review
        {
            StudyPlaceId = placeId,
            UserId = ids[author],
            Rating = rating,
            Comment = comment,
            CreatedOnUtc = Noon.AddDays(-1)
        };
        context.Reviews.Add(added);
        await context.SaveChangesAsync();

        return added.Id;
    }

    private Task<int> AddPlaceAsync(string name, string owner) => AddPlaceAsync(application, ids, name, owner);

    private Task<int> AddReviewAsync(int placeId, string author, string comment, int rating)
        => AddReviewAsync(application, ids, placeId, author, comment, rating);

    private async Task AddReportAsync(
        int reviewId, string reporterName, ReviewReportReason reason = ReviewReportReason.Spam,
        string? details = null, DateTime? at = null)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        context.ReviewReports.Add(new ReviewReport
        {
            ReviewId = reviewId,
            ReporterId = ids[reporterName],
            Reason = reason,
            Details = details,
            CreatedOnUtc = at ?? Noon
        });
        await context.SaveChangesAsync();
    }

    private async Task MakePrivateAsync(int placeId)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        await context.StudyPlaces.Where(p => p.Id == placeId).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsPublic, false));
    }

    private async Task<List<ReviewReport>> StoredReportsAsync()
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        return await context.ReviewReports.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
    }

    private async Task<List<Review>> StoredReviewsAsync()
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        return await context.Reviews.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
    }

    private async Task<bool> PlaceExistsAsync(int id)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        return await context.StudyPlaces.AnyAsync(p => p.Id == id);
    }

    private Task<string> PlacePageAsync(HttpClient client) => client.GetStringAsync($"/StudyPlaces/Details/{place}");

    // The confirmation page as the administrator reaches it: with the link of the details page,
    // which carries what was seen there.
    private static async Task<string> PageAsync(HttpClient client, string action, int id, string query = "")
    {
        var details = await client.GetStringAsync($"{Queue}/Details/{id}{query}");

        return await client.GetStringAsync(LinkOf(details, action, id));
    }

    private static string LinkOf(string details, string action, int id)
        => WebUtility.HtmlDecode(Regex.Match(details, $"href=\"({Regex.Escape(Queue)}/{action}/{id}[^\"]*)\"").Groups[1].Value);

    // Goes through the details and the confirmation page and sends the form, as the administrator does.
    private static async Task<HttpResponseMessage> ConfirmAsync(HttpClient client, string action, int id)
    {
        var page = await PageAsync(client, action, id);

        return await client.PostAsync($"{Queue}/{action}/{id}", new FormUrlEncodedContent(Hidden(page)));
    }

    // The hidden fields of the form of the page, the token among them.
    private static Dictionary<string, string> Hidden(string page)
    {
        var fields = new Dictionary<string, string>();

        foreach (Match tag in Regex.Matches(page, "<input[^>]*type=\"hidden\"[^>]*>"))
        {
            var name = Regex.Match(tag.Value, "name=\"([^\"]*)\"").Groups[1].Value;
            fields[name] = WebUtility.HtmlDecode(Regex.Match(tag.Value, "value=\"([^\"]*)\"").Groups[1].Value);
        }

        return fields;
    }

    // The token comes from the form that the user would have submitted.
    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, string formUrl, Dictionary<string, string> fields)
    {
        var token = Hidden(await client.GetStringAsync(formUrl))["__RequestVerificationToken"];

        return await client.PostAsync(url, new FormUrlEncodedContent(fields.Append(new("__RequestVerificationToken", token))));
    }

    private static string Location(HttpResponseMessage response) => response.Headers.Location?.OriginalString ?? string.Empty;

    private static List<string> Rows(string page)
        => Regex.Matches(Regex.Match(page, "<tbody>(.*?)</tbody>", RegexOptions.Singleline).Groups[1].Value, "<tr>(.*?)</tr>", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value)
            .ToList();

    private static List<string> Cells(string row)
        => Regex.Matches(row, "<t[hd][^>]*>(.*?)</t[hd]>", RegexOptions.Singleline)
            .Select(m => Regex.Replace(m.Groups[1].Value, "<[^>]+>", string.Empty).Trim())
            .ToList();

    // The value in the row of a table of the dashboard with the label.
    private static string Row(string page, string label)
        => Regex.Match(page, $"<th scope=\"row\" class=\"fw-normal\">{label}</th>\\s*<td[^>]*>(\\d+)</td>").Groups[1].Value;

    // What the reviews of the place show, without the buttons that depend on the visitor.
    private static string Reviews(string page)
        => string.Join("|", Regex.Matches(page, "multiline-text\">([^<]*)<").Select(m => m.Groups[1].Value));
}
