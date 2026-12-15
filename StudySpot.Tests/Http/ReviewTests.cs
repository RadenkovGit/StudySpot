using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Http;

[TestFixture]
[Category("Database")]
public class ReviewTests
{
    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient clientA = null!;
    private HttpClient clientB = null!;
    private string userA = null!;
    private string userB = null!;

    private int sharedPlace;
    private int privatePlaceOfA;
    private int privatePlaceOfB;

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication();
        userA = await AddUserAsync("anna");
        userB = await AddUserAsync("boris");

        using (var scope = application.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var places = new[]
            {
                NewPlace("Shared hall", userA, isPublic: true),
                NewPlace("Secret of Anna", userA, isPublic: false),
                NewPlace("Secret of Boris", userB, isPublic: false)
            };
            context.StudyPlaces.AddRange(places);
            await context.SaveChangesAsync();
            (sharedPlace, privatePlaceOfA, privatePlaceOfB) = (places[0].Id, places[1].Id, places[2].Id);
        }

        anonymous = application.CreateAnonymousClient();
        clientA = await application.CreateClientForAsync("anna");
        clientB = await application.CreateClientForAsync("boris");
    }

    [TearDown]
    public void TearDown()
    {
        anonymous.Dispose();
        clientA.Dispose();
        clientB.Dispose();
        application.Dispose();
    }

    [Test]
    public async Task AReview_CanBeAddedEditedAndDeleted()
    {
        var before = await PlacePageAsync(clientB);
        var createForm = await clientB.GetStringAsync($"/Reviews/Create?placeId={sharedPlace}");
        using var created = await CreateAsync(clientB, sharedPlace, "4", "Calm in the mornings.");
        var afterCreate = await clientB.GetStringAsync(Location(created));
        var listAfterCreate = await clientB.GetStringAsync("/StudyPlaces");

        var id = (await StoredAsync()).Single().Id;
        var editForm = await clientB.GetStringAsync($"/Reviews/Edit/{id}");
        using var edited = await PostAsync(clientB, $"/Reviews/Edit/{id}", Fields("2", "Crowded lately."));
        var afterEdit = await clientB.GetStringAsync(Location(edited));

        var confirmation = await clientB.GetStringAsync($"/Reviews/Delete/{id}");
        var stillThere = await StoredAsync();
        using var deleted = await PostAsync(clientB, $"/Reviews/Delete/{id}");
        var afterDelete = await clientB.GetStringAsync(Location(deleted));
        var listAfterDelete = await clientB.GetStringAsync("/StudyPlaces");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Does.Contain("This place has no reviews yet.").And.Contain(">Add review</a>"));
            Assert.That(createForm, Does.Contain($"action=\"/Reviews/Create?placeId={sharedPlace}\"").And.Contain("Shared hall"));

            Assert.That(Location(created), Is.EqualTo($"/StudyPlaces/Details/{sharedPlace}"));
            Assert.That(afterCreate, Does.Contain("Your review was added.").And.Contain("Calm in the mornings."));
            Assert.That(afterCreate, Does.Contain("<strong>4.0</strong>").And.Contain("1 review").And.Contain("Your review</span>"));
            Assert.That(afterCreate, Does.Contain("Edit your review").And.Contain("Delete your review"));
            Assert.That(afterCreate, Does.Not.Contain(">Add review</a>"));
            Assert.That(listAfterCreate, Does.Contain("4.0 / 5 (1)"));

            Assert.That(editForm, Does.Contain("Calm in the mornings.").And.Contain("<option value=\"4\" selected=\"selected\">4</option>"));
            Assert.That(afterEdit, Does.Contain("Your review was updated.").And.Contain("Crowded lately."));
            Assert.That(afterEdit, Does.Contain("<strong>2.0</strong>").And.Contain("(edited "));
            Assert.That(afterEdit, Does.Not.Contain("Calm in the mornings."));

            Assert.That(confirmation, Does.Contain("Are you sure").And.Contain("Crowded lately."));
            Assert.That(stillThere, Has.Count.EqualTo(1));
            Assert.That(afterDelete, Does.Contain("Your review was deleted.").And.Contain("This place has no reviews yet."));
            Assert.That(afterDelete, Does.Contain(">Add review</a>"));
            Assert.That(listAfterDelete, Does.Not.Contain("4.0 / 5").And.Not.Contain("2.0 / 5").And.Contain("No reviews"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task Reviews_AreAnonymousAndReadableWithoutSigningIn()
    {
        var third = await AddUserAsync("carla");
        await AddReviewAsync(sharedPlace, userB, 5, "Lovely windows.");
        await AddReviewAsync(sharedPlace, third, 4, "Good chairs.", minute: 1);

        var page = await PlacePageAsync(anonymous);
        var list = await anonymous.GetStringAsync("/StudyPlaces");
        var own = await PlacePageAsync(clientB);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("Lovely windows.").And.Contain("Good chairs.").And.Contain("<strong>4.5</strong>").And.Contain("2 reviews"));
            Assert.That(page.IndexOf("Good chairs.", StringComparison.Ordinal), Is.LessThan(page.IndexOf("Lovely windows.", StringComparison.Ordinal)));
            Assert.That(page, Does.Not.Contain("/Reviews/").And.Not.Contain("Your review"));
            Assert.That(list, Does.Contain("4.5 / 5 (2)"));

            foreach (var html in new[] { page, list, own })
            {
                Assert.That(html, Does.Not.Contain("boris@").And.Not.Contain("carla").And.Not.Contain("anna@"));
                Assert.That(html, Does.Not.Contain(userB).And.Not.Contain(third).And.Not.Contain(userA));
            }

            Assert.That(Regex.Matches(own, "Your review</span>"), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AnonymousVisitors_CannotChangeReviews()
    {
        var id = await AddReviewAsync(sharedPlace, userB, 5, "Lovely windows.");
        var addresses = new[] { $"/Reviews/Create?placeId={sharedPlace}", $"/Reviews/Edit/{id}", $"/Reviews/Delete/{id}" };

        using (Assert.EnterMultipleScope())
        {
            foreach (var address in addresses)
            {
                using var get = await anonymous.GetAsync(address);
                using var post = await anonymous.PostAsync(address, new FormUrlEncodedContent(Fields("1", "Overwritten")));

                Assert.That(get.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"), address);
                Assert.That(post.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"), address);
            }

            Assert.That((await StoredAsync()).Select(r => r.Comment), Is.EqualTo(new[] { "Lovely windows." }));
        }
    }

    [Test]
    public async Task Owners_CannotReviewTheirOwnPlace()
    {
        var page = await PlacePageAsync(clientA);

        using var get = await clientA.GetAsync($"/Reviews/Create?placeId={sharedPlace}");
        using var post = await CreateAsync(clientA, sharedPlace, "5", "My own place.");
        using var hidden = await CreateAsync(clientA, privatePlaceOfA, "5", "My own place.");
        var afterwards = await clientA.GetStringAsync(Location(post));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Not.Contain(">Add review</a>"));
            Assert.That(Location(get), Is.EqualTo($"/StudyPlaces/Details/{sharedPlace}"));
            Assert.That(Location(post), Is.EqualTo($"/StudyPlaces/Details/{sharedPlace}"));
            Assert.That(Location(hidden), Is.EqualTo($"/StudyPlaces/Details/{privatePlaceOfA}"));
            Assert.That(afterwards, Does.Contain("You cannot review your own place."));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task APrivatePlace_HasNoReviewSection()
    {
        var page = await clientA.GetStringAsync($"/StudyPlaces/Details/{privatePlaceOfA}");

        Assert.That(page, Does.Not.Contain("id=\"reviews\"").And.Not.Contain("/Reviews/"));
    }

    [TestCase("hidden")]
    [TestCase("9999")]
    [TestCase("-1")]
    [TestCase("abc")]
    [TestCase("")]
    public async Task APlaceTheUserCannotSee_CannotBeReviewed(string placeId)
    {
        placeId = placeId == "hidden" ? privatePlaceOfB.ToString() : placeId;

        using var get = await clientA.GetAsync($"/Reviews/Create?placeId={placeId}");
        using var post = await PostAsync(clientA, $"/Reviews/Create?placeId={placeId}", Fields("5", "Sneaking in."));
        var list = await clientA.GetStringAsync(Location(post));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(Location(post), Is.EqualTo("/StudyPlaces"));
            Assert.That(list, Does.Contain("That place is not available, so your review was not saved."));
            Assert.That(list, Does.Not.Contain("Secret of Boris"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [TestCase("hidden")]
    [TestCase("deleted")]
    public async Task APlaceThatGoesAwayWhileTheFormIsOpen_IsNotReviewed(string change)
    {
        var form = await clientB.GetStringAsync($"/Reviews/Create?placeId={sharedPlace}");

        using var changed = change == "hidden"
            ? await PostAsync(clientA, $"/StudyPlaces/Edit/{sharedPlace}", SharedPlace(isPublic: false))
            : await PostAsync(clientA, $"/StudyPlaces/Delete/{sharedPlace}");
        using var post = await CreateAsync(clientB, sharedPlace, "5", "Too late for this.");
        var list = await clientB.GetStringAsync(Location(post));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(form, Does.Contain("Shared hall"));
            Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(list, Does.Contain("your review was not saved."));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task ASecondReview_IsRefusedWithAMessage()
    {
        using var first = await CreateAsync(clientB, sharedPlace, "4", "First opinion.");

        using var get = await clientB.GetAsync($"/Reviews/Create?placeId={sharedPlace}");
        using var second = await CreateAsync(clientB, sharedPlace, "1", "Second opinion.");
        var page = await clientB.GetStringAsync(Location(second));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(get), Is.EqualTo($"/StudyPlaces/Details/{sharedPlace}"));
            Assert.That(page, Does.Contain("You have already reviewed this place."));
            Assert.That((await StoredAsync()).Select(r => r.Comment), Is.EqualTo(new[] { "First opinion." }));
        }
    }

    [Test]
    public async Task TheReviewsOfOthers_CannotBeOpenedOrChanged()
    {
        var id = await AddReviewAsync(sharedPlace, userB, 5, "Lovely windows.");

        using var editForm = await clientA.GetAsync($"/Reviews/Edit/{id}");
        using var deleteForm = await clientA.GetAsync($"/Reviews/Delete/{id}");
        using var edit = await PostAsync(clientA, $"/Reviews/Edit/{id}", Fields("1", "Overwritten"));
        using var delete = await PostAsync(clientA, $"/Reviews/Delete/{id}");
        using var missing = await PostAsync(clientA, "/Reviews/Edit/9999", Fields("1", "Overwritten"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                new[] { editForm, deleteForm, edit, delete, missing }.Select(r => r.StatusCode),
                Is.All.EqualTo(HttpStatusCode.NotFound));
            Assert.That((await StoredAsync()).Select(r => (r.Rating, r.Comment)), Is.EqualTo(new[] { (5, "Lovely windows.") }));
        }
    }

    [TestCase("Create?placeId={0}")]
    [TestCase("Edit/{1}")]
    [TestCase("Delete/{1}")]
    public async Task Changes_WithoutAnAntiforgeryToken_AreRefused(string address)
    {
        var id = await AddReviewAsync(sharedPlace, userB, 5, "Lovely windows.");

        using var response = await clientB.PostAsync(
            "/Reviews/" + string.Format(address, sharedPlace, id),
            new FormUrlEncodedContent(Fields("1", "Overwritten")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That((await StoredAsync()).Select(r => r.Comment), Is.EqualTo(new[] { "Lovely windows." }));
        }
    }

    [Test]
    public async Task SubmittedIdentifiers_AreIgnored()
    {
        var submitted = Fields("3", "Only my words.");
        submitted["UserId"] = userA;
        submitted["StudyPlaceId"] = privatePlaceOfA.ToString();
        submitted["placeId"] = privatePlaceOfA.ToString();
        submitted["Id"] = "999";
        submitted["CreatedOnUtc"] = "2000-01-01";
        submitted["ModifiedOnUtc"] = "2000-01-01";

        using var created = await PostAsync(clientB, $"/Reviews/Create?placeId={sharedPlace}", submitted);
        var first = (await StoredAsync()).Single();

        using var edited = await PostAsync(clientB, $"/Reviews/Edit/{first.Id}", submitted);
        var second = (await StoredAsync()).Single();

        using (Assert.EnterMultipleScope())
        {
            foreach (var review in new[] { first, second })
            {
                Assert.That((review.Id, review.UserId, review.StudyPlaceId), Is.EqualTo((first.Id, userB, sharedPlace)));
                Assert.That(review.CreatedOnUtc.Year, Is.GreaterThan(2000));
            }

            Assert.That(first.ModifiedOnUtc, Is.Null);
            Assert.That(second.ModifiedOnUtc!.Value.Year, Is.GreaterThan(2000));
        }
    }

    [TestCase("", "Long enough", "Please select a rating.")]
    [TestCase("0", "Long enough", "The field Rating must be between 1 and 5.")]
    [TestCase("6", "Long enough", "The field Rating must be between 1 and 5.")]
    [TestCase("abc", "Long enough", "is not valid for Rating.")]
    [TestCase("2.5", "Long enough", "is not valid for Rating.")]
    [TestCase("3", "", "Please enter a comment.")]
    [TestCase("3", " \r\n\t ", "Please enter a comment.")]
    [TestCase("3", "abcd", "minimum length of 5")]
    [TestCase("3", "   abcd \r\n ", "minimum length of 5")]
    public async Task InvalidReviews_ShowAMessageAndStoreNothing(string rating, string comment, string message)
    {
        using var response = await CreateAsync(clientB, sharedPlace, rating, comment);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(html, Does.Contain(message).And.Contain("Shared hall"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [TestCase("1", 5)]
    [TestCase("5", 500)]
    public async Task ReviewsAtTheLimits_AreAccepted(string rating, int length)
    {
        using var response = await CreateAsync(clientB, sharedPlace, rating, $"  {new string('a', length)}  ");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That((await StoredAsync()).Select(r => r.Comment.Length), Is.EqualTo(new[] { length }));
        }
    }

    [Test]
    public async Task ACommentThatIsTooLong_IsRefused()
    {
        using var response = await CreateAsync(clientB, sharedPlace, "3", new string('a', 501));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("maximum length of 500"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    // A browser sends each line break as two characters but counts it as one.
    [Test]
    public async Task LineBreaks_CountAsOneCharacterAndAreKept()
    {
        var comment = string.Join("\r\n", Enumerable.Repeat(new string('a', 99), 5));

        using var response = await CreateAsync(clientB, sharedPlace, "3", comment);
        var stored = (await StoredAsync()).Single().Comment;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(stored, Is.EqualTo(comment.Replace("\r\n", "\n")).And.Length.EqualTo(499));
        }
    }

    [Test]
    public async Task AnInvalidEdit_KeepsTheStoredReview()
    {
        var id = await AddReviewAsync(sharedPlace, userB, 5, "Lovely windows.");

        using var response = await PostAsync(clientB, $"/Reviews/Edit/{id}", Fields("9", "no"));
        var html = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(html, Does.Contain($"action=\"/Reviews/Edit/{id}\"").And.Contain("Shared hall"));
            Assert.That(html, Does.Contain("between 1 and 5").And.Contain("minimum length of 5"));
            Assert.That((await StoredAsync()).Select(r => (r.Rating, r.Comment)), Is.EqualTo(new[] { (5, "Lovely windows.") }));
        }
    }

    [Test]
    public async Task TheForm_CarriesTheRulesToTheBrowser()
    {
        var form = await clientB.GetStringAsync($"/Reviews/Create?placeId={sharedPlace}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(form, Does.Contain("data-val-required=\"Please select a rating.\""));
            Assert.That(form, Does.Contain("data-val-required=\"Please enter a comment.\""));
            Assert.That(form, Does.Contain("data-val-length-min=\"5\"").And.Contain("maxlength=\"500\""));
            Assert.That(form, Does.Contain("jquery.validate.unobtrusive"));
        }
    }

    [Test]
    public async Task BothForms_CheckTheCommentWithoutSurroundingWhitespace()
    {
        var createForm = await clientB.GetStringAsync($"/Reviews/Create?placeId={sharedPlace}");
        var id = await AddReviewAsync(sharedPlace, userB, 5, "Lovely windows.");
        var forms = new[] { createForm, await clientB.GetStringAsync($"/Reviews/Edit/{id}") };

        foreach (var form in forms)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(form, Does.Contain("data-val-trimmedlength=\"true\""));
                Assert.That(form, Does.Contain("data-val-trimmedlength-min=\"5\"").And.Contain("data-val-trimmedlength-max=\"500\""));
                Assert.That(form, Does.Contain("src=\"/js/review-form.js\""));
            }
        }

        var script = await anonymous.GetStringAsync("/js/review-form.js");
        Assert.That(script, Does.Contain("addMethod(\"trimmedlength\"").And.Contain("adapters.add(\"trimmedlength\""));
    }

    [Test]
    public async Task HtmlInAComment_IsShownAsText()
    {
        const string comment = "<script>alert('x')</script> & \"quotes\"";

        using var response = await CreateAsync(clientB, sharedPlace, "3", comment);
        var page = await PlacePageAsync(anonymous);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await StoredAsync()).Single().Comment, Is.EqualTo(comment));
            Assert.That(page, Does.Not.Contain("<script>alert"));
            Assert.That(page, Does.Contain("&lt;script&gt;alert"));
            Assert.That(WebUtility.HtmlDecode(page), Does.Contain(comment));
        }
    }

    [Test]
    public async Task Reviews_ArePagedOnThePageOfThePlace()
    {
        for (var number = 0; number < 11; number++)
        {
            await AddReviewAsync(sharedPlace, await AddUserAsync($"reader{number}"), 4, $"Opinion {number:00}", number);
        }

        var first = await PlacePageAsync(anonymous);
        var link = Regex.Match(first, "aria-label=\"Next page\" href=\"([^\"]+)\"").Groups[1].Value;
        var second = await anonymous.GetStringAsync(link);
        var nonsense = await anonymous.GetStringAsync($"/StudyPlaces/Details/{sharedPlace}?page=abc");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(link, Is.EqualTo($"/StudyPlaces/Details/{sharedPlace}?page=2#reviews"));
            Assert.That(Comments(first), Is.EqualTo(Enumerable.Range(1, 10).Reverse().Select(n => $"Opinion {n:00}")));
            Assert.That(Comments(second), Is.EqualTo(new[] { "Opinion 00" }));
            Assert.That(Comments(nonsense), Is.EqualTo(Comments(first)));
            Assert.That(second, Does.Contain("11 reviews"));
        }
    }

    [Test]
    public async Task AReviewedPlace_CannotBeHiddenOrDeleted()
    {
        await AddReviewAsync(sharedPlace, userB, 5, "Lovely windows.");

        using var hide = await PostAsync(clientA, $"/StudyPlaces/Edit/{sharedPlace}", SharedPlace(isPublic: false));
        var confirmation = await clientA.GetStringAsync($"/StudyPlaces/Delete/{sharedPlace}");
        using var delete = await PostAsync(clientA, $"/StudyPlaces/Delete/{sharedPlace}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                await hide.Content.ReadAsStringAsync(),
                Does.Contain("This place has to stay public because other users have reviewed it."));
            Assert.That(confirmation, Does.Contain("cannot be deleted because other users have reviewed it."));
            Assert.That(confirmation, Does.Not.Contain(">Delete</button>").And.Not.Contain("Are you sure"));
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await delete.Content.ReadAsStringAsync(), Does.Contain("other users have reviewed it."));
            Assert.That(await PlacePageAsync(anonymous), Does.Contain("Lovely windows."));
        }
    }

    private static StudyPlace NewPlace(string name, string ownerId, bool isPublic)
        => new() { Name = name, Location = "Main Street 1", PlaceTypeId = 1, OwnerId = ownerId, IsPublic = isPublic };

    private static Dictionary<string, string> SharedPlace(bool isPublic) => new()
    {
        ["Name"] = "Shared hall",
        ["Location"] = "Main Street 1",
        ["PlaceTypeId"] = "1",
        ["IsPublic"] = isPublic ? "true" : "false"
    };

    private static Dictionary<string, string> Fields(string rating, string comment)
        => new() { ["Rating"] = rating, ["Comment"] = comment };

    private static string Location(HttpResponseMessage response) => response.Headers.Location?.OriginalString ?? string.Empty;

    private static List<string> Comments(string html)
        => Regex.Matches(html, "multiline-text\">(Opinion \\d+)<").Select(m => m.Groups[1].Value).ToList();

    private Task<string> PlacePageAsync(HttpClient client) => client.GetStringAsync($"/StudyPlaces/Details/{sharedPlace}");

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, int placeId, string rating, string comment)
        => PostAsync(client, $"/Reviews/Create?placeId={placeId}", Fields(rating, comment));

    // Takes the token from a form that the signed-in user can always open.
    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, Dictionary<string, string>? fields = null)
    {
        var form = await client.GetStringAsync("/StudyPlaces/Create");
        var token = Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await client.PostAsync(
            url,
            new FormUrlEncodedContent((fields ?? new()).Append(new("__RequestVerificationToken", token))));
    }

    private async Task<string> AddUserAsync(string name)
    {
        using var scope = application.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test" };
        await users.CreateAsync(user);

        return user.Id;
    }

    private async Task<int> AddReviewAsync(int placeId, string userId, int rating, string comment, int minute = 0)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        var review = new Review
        {
            StudyPlaceId = placeId,
            UserId = userId,
            Rating = rating,
            Comment = comment,
            CreatedOnUtc = new DateTime(2026, 3, 1, 8, minute, 0, DateTimeKind.Utc)
        };
        context.Reviews.Add(review);
        await context.SaveChangesAsync();

        return review.Id;
    }

    private async Task<List<Review>> StoredAsync()
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        return await context.Reviews.AsNoTracking().ToListAsync();
    }
}
