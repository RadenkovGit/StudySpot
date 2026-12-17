using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Http;

[TestFixture]
[Category("Database")]
public class ReviewReportTests
{
    private const string Sent = "Thank you. An administrator will review your report.";
    private const string Gone = "That review is no longer available, so your report was not submitted.";

    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient owner = null!;
    private HttpClient author = null!;
    private HttpClient reader = null!;
    private string ownerId = null!;
    private string authorId = null!;
    private string readerId = null!;

    private int place;
    private int review;

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication();
        (ownerId, authorId, readerId, place, review) = await ArrangeAsync(application);

        anonymous = application.CreateAnonymousClient();
        owner = await application.CreateClientForAsync("anna");
        author = await application.CreateClientForAsync("boris");
        reader = await application.CreateClientForAsync("carla");
    }

    [TearDown]
    public void TearDown()
    {
        anonymous.Dispose();
        owner.Dispose();
        author.Dispose();
        reader.Dispose();
        application.Dispose();
    }

    [Test]
    public async Task TheReportLink_IsOfferedOnlyToSignedInUsersOtherThanTheAuthor()
    {
        var link = $"href=\"/ReviewReports/Create/{review}\"";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await PlacePageAsync(anonymous), Does.Not.Contain("/ReviewReports/").And.Not.Contain("Reported"));
            Assert.That(await PlacePageAsync(author), Does.Not.Contain("/ReviewReports/").And.Not.Contain("Reported"));
            Assert.That(await PlacePageAsync(owner), Does.Contain(link));
            Assert.That(await PlacePageAsync(reader), Does.Contain(link));
        }
    }

    [Test]
    public async Task TheForm_ShowsTheReviewAndCarriesTheRulesToTheBrowser()
    {
        var form = await reader.GetStringAsync($"/ReviewReports/Create/{review}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(form, Does.Contain("Shared hall").And.Contain("Rating: 4 / 5").And.Contain("Lovely windows."));
            Assert.That(form, Does.Contain($"action=\"/ReviewReports/Create/{review}\""));
            Assert.That(form, Does.Contain("An administrator will review your report."));
            Assert.That(
                Regex.Matches(form, "<option[^>]*value=\"(\\d*)\"[^>]*>([^<]+)</option>")
                    .Select(m => $"{m.Groups[1].Value} {m.Groups[2].Value}"),
                Is.EqualTo(new[]
                {
                    " Select a reason...", "1 Spam or advertising", "2 Offensive or abusive content",
                    "3 Misleading information", "4 Irrelevant content", "5 Other"
                }));
            Assert.That(form, Does.Not.Contain("selected="));
            Assert.That(form, Does.Contain("data-val-required=\"Please select a reason.\""));
            Assert.That(form, Does.Contain("data-val-trimmedlength-min=\"0\"").And.Contain("data-val-trimmedlength-max=\"300\""));
            Assert.That(form, Does.Contain("data-val-length=\"The details can be at most 300 characters.\""));
            Assert.That(form, Does.Contain("src=\"/js/review-form.js\""));
            Assert.That(Regex.Matches(form, "class=\"field-message\""), Has.Count.EqualTo(2));
            Assert.That(form, Does.Contain(">Submit report</button>").And.Contain($"href=\"/StudyPlaces/Details/{place}#reviews\">Cancel</a>"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task AReport_IsStoredAndShownOnlyToItsReporter()
    {
        using var response = await ReportAsync(reader, review, "2", "  Secret remark.  ");
        var after = await reader.GetStringAsync(Location(response));

        var stored = (await StoredAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"/StudyPlaces/Details/{place}#reviews"));
            Assert.That(after, Does.Contain(Sent).And.Contain("Reported</span>").And.Not.Contain("/ReviewReports/"));
            Assert.That(
                (stored.ReviewId, stored.ReporterId, stored.Reason, stored.Details),
                Is.EqualTo((review, readerId, ReviewReportReason.Offensive, "Secret remark.")));

            Assert.That(await PlacePageAsync(owner), Does.Contain($"/ReviewReports/Create/{review}").And.Not.Contain("Reported"));
            Assert.That(await PlacePageAsync(anonymous), Does.Not.Contain("Reported"));
            Assert.That(await PlacePageAsync(author), Does.Not.Contain("Reported"));

            foreach (var page in new[] { after, await PlacePageAsync(owner), await PlacePageAsync(anonymous), await PlacePageAsync(author) })
            {
                Assert.That(page, Does.Not.Contain("Secret remark.").And.Not.Contain("Offensive or abusive"));
            }

            Assert.That(await anonymous.GetStringAsync("/StudyPlaces"), Does.Contain("4.0 / 5 (1)"));
            Assert.That(after, Does.Contain("<strong>4.0</strong>").And.Contain("1 review").And.Contain("Lovely windows."));
        }
    }

    [Test]
    public async Task TheOwnerOfThePlaceAndOtherUsers_ReportIndependently()
    {
        using var first = await ReportAsync(owner, review, "1");
        using var second = await ReportAsync(reader, review, "5");

        var pages = new[] { await PlacePageAsync(owner), await PlacePageAsync(reader) };

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await StoredAsync()).Select(r => r.ReporterId), Is.EquivalentTo(new[] { ownerId, readerId }));
            foreach (var page in pages)
            {
                Assert.That(page, Does.Contain("Reported</span>"));
                Assert.That(page, Does.Not.Contain("anna@").And.Not.Contain("boris").And.Not.Contain(authorId));
            }
        }
    }

    [Test]
    public async Task AnonymousVisitors_AreSentToSignInAndReturnToTheForm()
    {
        using var get = await anonymous.GetAsync($"/ReviewReports/Create/{review}?page=2");
        using var post = await anonymous.PostAsync(
            $"/ReviewReports/Create/{review}?page=2", new FormUrlEncodedContent(Fields("1", "Expired.")));
        var returnUrl = WebUtility.UrlDecode(post.Headers.Location!.Query.Split("ReturnUrl=")[1]);
        var formAfterSignIn = await reader.GetStringAsync(returnUrl);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(get.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"));
            Assert.That(post.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"));
            Assert.That(returnUrl, Is.EqualTo($"/ReviewReports/Create/{review}?page=2"));
            Assert.That(formAfterSignIn, Does.Contain("Submit report"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task TheAuthor_CannotReportTheOwnReview()
    {
        using var get = await author.GetAsync($"/ReviewReports/Create/{review}");
        using var post = await ReportAsync(author, review, "1");
        var page = await author.GetStringAsync(Location(post));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(get), Is.EqualTo($"/StudyPlaces/Details/{place}#reviews"));
            Assert.That(Location(post), Is.EqualTo($"/StudyPlaces/Details/{place}#reviews"));
            Assert.That(page, Does.Contain("You cannot report your own review."));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task ASecondReport_IsRefusedWithAMessage()
    {
        using var first = await ReportAsync(reader, review, "1", "First.");

        using var get = await reader.GetAsync($"/ReviewReports/Create/{review}");
        using var second = await ReportAsync(reader, review, "5", "Second.");
        var page = await reader.GetStringAsync(Location(second));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(get), Is.EqualTo($"/StudyPlaces/Details/{place}#reviews"));
            Assert.That(Location(second), Is.EqualTo($"/StudyPlaces/Details/{place}#reviews"));
            Assert.That(page, Does.Contain("You have already reported this review."));
            Assert.That((await StoredAsync()).Select(r => r.Details), Is.EqualTo(new[] { "First." }));
        }
    }

    [TestCase("9999")]
    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("abc")]
    [TestCase("")]
    [TestCase("private")]
    public async Task AReviewThatCannotBeSeen_CannotBeReported(string id)
    {
        if (id == "private")
        {
            var hidden = await AddPlaceAsync(application, "Secret of Anna", ownerId, isPublic: false);
            id = (await AddReviewAsync(application, hidden, authorId, "Hidden opinion.")).ToString();
        }

        using var get = await reader.GetAsync($"/ReviewReports/Create/{id}");
        using var post = await PostAsync(reader, $"/ReviewReports/Create/{id}", Fields("1"));
        var list = await reader.GetStringAsync(Location(post));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(await get.Content.ReadAsStringAsync(), Does.Not.Contain("Hidden opinion.").And.Not.Contain("Secret of Anna"));
            Assert.That(Location(post), Is.EqualTo("/StudyPlaces"));
            Assert.That(list, Does.Contain(Gone).And.Not.Contain("Secret of Anna"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task AReviewThatIsDeletedWhileTheFormIsOpen_IsNotReported()
    {
        var form = await reader.GetStringAsync($"/ReviewReports/Create/{review}");

        using var deleted = await PostAsync(author, $"/Reviews/Delete/{review}");
        using var post = await ReportAsync(reader, review, "1");
        var list = await reader.GetStringAsync(Location(post));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(form, Does.Contain("Lovely windows."));
            Assert.That(Location(post), Is.EqualTo("/StudyPlaces"));
            Assert.That(list, Does.Contain(Gone));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [TestCase("", "Please select a reason.")]
    [TestCase("0", "The value '0' is invalid.")]
    [TestCase("6", "The value '6' is invalid.")]
    [TestCase("99", "The value '99' is invalid.")]
    [TestCase("-1", "The value '-1' is invalid.")]
    [TestCase("abc", "The value 'abc' is not valid for Reason.")]
    public async Task AMissingOrUnknownReason_ShowsAMessageAndKeepsTheDetails(string reason, string message)
    {
        using var response = await ReportAsync(reader, review, reason, "Keep these words.");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(html, Does.Contain(message).And.Contain("Lovely windows.").And.Contain("Shared hall"));
            Assert.That(html, Does.Match("<textarea[^>]*>\\s*Keep these words.</textarea>"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task TooLongDetails_AreRefusedAndTheChoiceIsKept()
    {
        var details = new string('a', 301);

        using var response = await ReportAsync(reader, review, "3", details);
        var html = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(html, Does.Contain("The details can be at most 300 characters.").And.Contain(details));
            Assert.That(html, Does.Contain("<option selected=\"selected\" value=\"3\">Misleading information</option>"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    // A browser sends each line break as two characters but counts it as one.
    [Test]
    public async Task DetailsAtTheLimit_AreStoredInFull()
    {
        var details = string.Join("\r\n", Enumerable.Repeat(new string('a', 99), 3));

        using var response = await ReportAsync(reader, review, "1", $"   {details}a   ");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That((await StoredAsync()).Single().Details, Has.Length.EqualTo(300));
        }
    }

    [TestCase("")]
    [TestCase("   \r\n  ")]
    public async Task BlankDetails_AreStoredAsNone(string details)
    {
        using var response = await ReportAsync(reader, review, "4", details);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That((await StoredAsync()).Single().Details, Is.Null);
        }
    }

    [Test]
    public async Task AReport_WithoutAnAntiforgeryToken_IsRefused()
    {
        using var response = await reader.PostAsync(
            $"/ReviewReports/Create/{review}", new FormUrlEncodedContent(Fields("1")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task SubmittedIdentifiersAndValues_AreIgnored()
    {
        var otherPlace = await AddPlaceAsync(application, "Other hall", ownerId, isPublic: true);
        var otherReview = await AddReviewAsync(application, otherPlace, authorId, "Another opinion.");
        var fields = Fields("1");
        fields["Id"] = "999";
        fields["id"] = otherReview.ToString();
        fields["ReviewId"] = otherReview.ToString();
        fields["ReporterId"] = ownerId;
        fields["UserId"] = ownerId;
        fields["PlaceId"] = otherPlace.ToString();
        fields["StudyPlaceId"] = otherPlace.ToString();
        fields["CreatedOnUtc"] = "2000-01-01";

        using var response = await PostAsync(
            reader, $"/ReviewReports/Create/{review}?ReviewId={otherReview}&ReporterId={ownerId}", fields);

        var stored = (await StoredAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"/StudyPlaces/Details/{place}#reviews"));
            Assert.That((stored.ReviewId, stored.ReporterId), Is.EqualTo((review, readerId)));
            Assert.That(stored.Id, Is.Not.EqualTo(999));
            Assert.That(stored.CreatedOnUtc.Year, Is.GreaterThan(2000));
        }
    }

    [Test]
    public async Task SubmittedContent_IsShownAsText()
    {
        const string script = "<script>alert('x')</script>";
        var unsafeReview = await AddReviewAsync(application, place, ownerId, script + " opinion");

        // Without a reason the form comes back with the details.
        using var response = await ReportAsync(reader, unsafeReview, "", "</textarea>" + script);
        var html = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(html, Does.Not.Contain("<script>alert").And.Contain("&lt;script&gt;alert"));
            Assert.That(html, Does.Contain("&lt;/textarea&gt;"));
        }
    }

    [Test]
    public async Task ReportingFromALaterPage_ReturnsToThatPage()
    {
        for (var number = 1; number <= 10; number++)
        {
            var user = await AddUserAsync(application, $"reader{number}");
            await AddReviewAsync(application, place, user, $"Newer {number}", number);
        }

        var second = await reader.GetStringAsync($"/StudyPlaces/Details/{place}?page=2");
        var link = Regex.Match(second, "href=\"(/ReviewReports/Create/[^\"]+)\"").Groups[1].Value;
        var form = await reader.GetStringAsync(link);
        using var invalid = await ReportAsync(reader, review, "", page: "2");
        using var sent = await ReportAsync(reader, review, "1", page: "2");
        var after = await reader.GetStringAsync(Location(sent));
        using var again = await reader.GetAsync(link);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(link, Is.EqualTo($"/ReviewReports/Create/{review}?page=2"));
            Assert.That(form, Does.Contain($"action=\"/ReviewReports/Create/{review}?page=2\""));
            Assert.That(form, Does.Contain($"href=\"/StudyPlaces/Details/{place}?page=2#reviews\">Cancel</a>"));
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain($"action=\"/ReviewReports/Create/{review}?page=2\""));
            Assert.That(Location(sent), Is.EqualTo($"/StudyPlaces/Details/{place}?page=2#reviews"));
            Assert.That(after, Does.Contain("Reported</span>").And.Contain("Lovely windows."));
            Assert.That(Location(again), Is.EqualTo($"/StudyPlaces/Details/{place}?page=2#reviews"));
        }
    }

    [TestCase("abc")]
    [TestCase("-3")]
    [TestCase("https://example.test")]
    [TestCase("1")]
    public async Task APageThatIsNotALaterOne_IsLeftOutOfTheAddresses(string page)
    {
        var escaped = Uri.EscapeDataString(page);

        var form = await reader.GetStringAsync($"/ReviewReports/Create/{review}?page={escaped}");
        using var sent = await ReportAsync(reader, review, "1", page: escaped);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(form, Does.Contain($"action=\"/ReviewReports/Create/{review}\""));
            Assert.That(form, Does.Contain($"href=\"/StudyPlaces/Details/{place}#reviews\">Cancel</a>"));
            Assert.That(Location(sent), Is.EqualTo($"/StudyPlaces/Details/{place}#reviews"));
        }
    }

    [Test]
    public async Task EditingAndDeletingAReportedReview_StillWork()
    {
        using var reported = await ReportAsync(reader, review, "1");

        using var edited = await PostAsync(author, $"/Reviews/Edit/{review}", new() { ["Rating"] = "2", ["Comment"] = "Changed my words." });
        var pageAfterEdit = await PlacePageAsync(reader);
        var reportsAfterEdit = await StoredAsync();
        using var deleted = await PostAsync(author, $"/Reviews/Delete/{review}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(edited.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(pageAfterEdit, Does.Contain("Changed my words.").And.Contain("Reported</span>"));
            Assert.That(reportsAfterEdit, Has.Count.EqualTo(1));
            Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    // A database in a file, so that every request has its own connection and transaction.
    [Test]
    public async Task SimultaneousSubmissions_StoreOneReportForEachUser()
    {
        var path = Path.Combine(Path.GetTempPath(), $"studyspot-{Guid.NewGuid():N}.db");

        try
        {
            using var shared = new StudySpotApplication { ConnectionString = $"Data Source={path};Foreign Keys=True" };
            var (_, _, _, sharedPlace, sharedReview) = await ArrangeAsync(shared);
            using var first = await shared.CreateClientForAsync("anna");
            using var second = await shared.CreateClientForAsync("carla");
            var tokens = new[] { await TokenAsync(first), await TokenAsync(second) };

            var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(number => Task.Run(() =>
                (number % 2 == 0 ? first : second).PostAsync(
                    $"/ReviewReports/Create/{sharedReview}",
                    new FormUrlEncodedContent(Fields("1").Append(new("__RequestVerificationToken", tokens[number % 2])))))));

            using var scope = shared.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(responses.Select(Location), Is.All.EqualTo($"/StudyPlaces/Details/{sharedPlace}#reviews"));
                Assert.That(await context.ReviewReports.CountAsync(), Is.EqualTo(2));
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }

    // A public place of anna with a review of boris. Carla is one more user.
    private static async Task<(string Owner, string Author, string Reader, int Place, int Review)> ArrangeAsync(
        StudySpotApplication application)
    {
        var owner = await AddUserAsync(application, "anna");
        var author = await AddUserAsync(application, "boris");
        var reader = await AddUserAsync(application, "carla");
        var place = await AddPlaceAsync(application, "Shared hall", owner, isPublic: true);
        var review = await AddReviewAsync(application, place, author, "Lovely windows.");

        return (owner, author, reader, place, review);
    }

    private static async Task<string> AddUserAsync(StudySpotApplication application, string name)
    {
        using var scope = application.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test" };
        await users.CreateAsync(user);

        return user.Id;
    }

    private static async Task<int> AddPlaceAsync(StudySpotApplication application, string name, string owner, bool isPublic)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        var added = new StudyPlace { Name = name, Location = "Main Street 1", PlaceTypeId = 1, OwnerId = owner, IsPublic = isPublic };
        context.StudyPlaces.Add(added);
        await context.SaveChangesAsync();

        return added.Id;
    }

    private static async Task<int> AddReviewAsync(
        StudySpotApplication application, int placeId, string userId, string comment, int minute = 0)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        var added = new Review
        {
            StudyPlaceId = placeId,
            UserId = userId,
            Rating = 4,
            Comment = comment,
            CreatedOnUtc = new DateTime(2026, 3, 1, 8, minute, 0, DateTimeKind.Utc)
        };
        context.Reviews.Add(added);
        await context.SaveChangesAsync();

        return added.Id;
    }

    private async Task<List<ReviewReport>> StoredAsync()
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        return await context.ReviewReports.AsNoTracking().ToListAsync();
    }

    private Task<string> PlacePageAsync(HttpClient client) => client.GetStringAsync($"/StudyPlaces/Details/{place}");

    private static Dictionary<string, string> Fields(string reason, string details = "")
        => new() { ["Reason"] = reason, ["Details"] = details };

    private static string Location(HttpResponseMessage response) => response.Headers.Location?.OriginalString ?? string.Empty;

    private static Task<HttpResponseMessage> ReportAsync(
        HttpClient client, int reviewId, string reason, string details = "", string? page = null)
        => PostAsync(
            client,
            $"/ReviewReports/Create/{reviewId}" + (page == null ? string.Empty : $"?page={page}"),
            Fields(reason, details));

    // Takes the token from a form that the signed-in user can always open.
    private static async Task<string> TokenAsync(HttpClient client)
    {
        var form = await client.GetStringAsync("/StudyPlaces/Create");

        return Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, Dictionary<string, string>? fields = null)
    {
        var token = await TokenAsync(client);

        return await client.PostAsync(
            url,
            new FormUrlEncodedContent((fields ?? new()).Append(new("__RequestVerificationToken", token))));
    }
}
