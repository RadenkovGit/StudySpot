using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.Admin;
using StudySpot.ViewModels.ReviewReports;
using StudySpot.ViewModels.Reviews;
using StudySpot.ViewModels.StudyPlaces;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class ReviewModerationServiceTests
{
    private static readonly DateTime Noon = new(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private ReviewModerationService service = null!;

    private int place;
    private int review;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new ReviewModerationService(context);

        // Reviews and reports need users. A and B exist, these are twelve more reporters.
        using (var setup = database.CreateContext())
        {
            setup.Users.AddRange(Enumerable.Range(1, 12).Select(n => new ApplicationUser { Id = Reporter(n), UserName = Reporter(n) }));
            setup.SaveChanges();
        }

        place = database.AddPlace("Hall of A", ownerId: UserA, isPublic: true).Id;
        review = AddReview(place, UserB, 4, "Quiet and bright.");
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task GetPageAsync_WithoutReports_IsEmpty()
    {
        var page = await service.GetPageAsync(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page.Items, Is.Empty);
            Assert.That(page.Pagination.TotalItems, Is.Zero);
            Assert.That(page.Pagination.TotalPages, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task GetPageAsync_ShowsOneRowForEveryReportedReview_AndLeavesOutTheOthers()
    {
        var other = AddReview(database.AddPlace("Cafe of A", ownerId: UserA, isPublic: true).Id, UserB, 2, "Loud.");
        AddReview(database.AddPlace("Calm hall", ownerId: UserA, isPublic: true).Id, UserB, 5, "Never reported.");
        AddReport(review, Reporter(1), Noon.AddMinutes(1));
        AddReport(review, Reporter(2), Noon.AddMinutes(5));
        AddReport(review, Reporter(3), Noon.AddMinutes(3));
        AddReport(other, Reporter(1), Noon.AddMinutes(2));

        var page = await service.GetPageAsync(1);

        var first = page.Items[0];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(page.Pagination.TotalItems, Is.EqualTo(2));
            Assert.That(page.Items.Select(i => i.Id), Is.EqualTo(new[] { review, other }));
            Assert.That(
                (first.PlaceName, first.Rating, first.Comment, first.ReportsCount, first.LatestReportOnUtc),
                Is.EqualTo(("Hall of A", 4, "Quiet and bright.", 3, Noon.AddMinutes(5))));
            Assert.That(page.Items[1].ReportsCount, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task GetPageAsync_OrdersByTheLatestReportAndThenByTheNewestReview()
    {
        var older = AddReview(database.AddPlace("Second", ownerId: UserA, isPublic: true).Id, UserB, 3, "Second.");
        var sameTimeLow = AddReview(database.AddPlace("Third", ownerId: UserA, isPublic: true).Id, UserB, 3, "Third.");
        var sameTimeHigh = AddReview(database.AddPlace("Fourth", ownerId: UserA, isPublic: true).Id, UserB, 3, "Fourth.");
        AddReport(review, Reporter(1), Noon.AddHours(1));
        AddReport(older, Reporter(1), Noon.AddHours(3));
        AddReport(older, Reporter(2), Noon.AddHours(-5));
        AddReport(sameTimeLow, Reporter(1), Noon.AddHours(2));
        AddReport(sameTimeHigh, Reporter(1), Noon.AddHours(2));

        var page = await service.GetPageAsync(1);

        // An early report does not hide a late one, and equal times fall back to the higher id.
        Assert.That(page.Items.Select(i => i.Id), Is.EqualTo(new[] { older, sameTimeHigh, sameTimeLow, review }));
    }

    [Test]
    public async Task GetPageAsync_ShowsTenReviewsOnAPage_AndKeepsTheOrderBetweenPages()
    {
        var reviews = new List<int> { review };
        AddReport(review, Reporter(1), Noon);

        for (var number = 2; number <= 25; number++)
        {
            var added = AddReview(database.AddPlace($"Place {number}", ownerId: UserA, isPublic: true).Id, UserB, 3, $"Review {number}");
            AddReport(added, Reporter(1), Noon.AddMinutes(number));
            reviews.Add(added);
        }

        var first = await service.GetPageAsync(1);
        var second = await service.GetPageAsync(2);
        var last = await service.GetPageAsync(3);
        var beyond = await service.GetPageAsync(99);
        var before = await service.GetPageAsync(-4);

        var expected = reviews.AsEnumerable().Reverse().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Pagination.TotalItems, Is.EqualTo(25));
            Assert.That(first.Pagination.TotalPages, Is.EqualTo(3));
            Assert.That(first.Items.Select(i => i.Id), Is.EqualTo(expected.Take(10)));
            Assert.That(second.Items.Select(i => i.Id), Is.EqualTo(expected.Skip(10).Take(10)));
            Assert.That(last.Items.Select(i => i.Id), Is.EqualTo(expected.Skip(20)));
            Assert.That(beyond.Pagination.CurrentPage, Is.EqualTo(3));
            Assert.That(beyond.Items, Has.Count.EqualTo(5));
            Assert.That(before.Pagination.CurrentPage, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task GetPageAsync_UsesTheSameQueriesForAnyAmountOfData()
    {
        var counter = new QueryCounter();
        await using var watched = database.CreateContext(counter);
        await new ReviewModerationService(watched).GetPageAsync(1);
        var withoutReports = counter.Count;

        for (var number = 1; number <= 12; number++)
        {
            var added = AddReview(database.AddPlace($"Place {number}", ownerId: UserA, isPublic: true).Id, UserB, 3, "Review");
            AddReport(added, Reporter(number), Noon);
            AddReport(added, Reporter(number % 12 + 1), Noon);
        }

        counter.Commands.Clear();
        var page = await new ReviewModerationService(watched).GetPageAsync(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page.Items, Has.Count.EqualTo(10));
            // One for the number of reviews and one for the page.
            Assert.That(withoutReports, Is.EqualTo(2));
            Assert.That(counter.Count, Is.EqualTo(withoutReports));
            Assert.That(watched.ChangeTracker.Entries(), Is.Empty);
        }
    }

    [Test]
    public async Task GetAsync_DescribesTheReviewAsItIsNow()
    {
        var edited = new DateTime(2026, 3, 2, 9, 30, 0, DateTimeKind.Utc);
        await context.Reviews.Where(r => r.Id == review).ExecuteUpdateAsync(s => s.SetProperty(r => r.ModifiedOnUtc, edited));
        AddReport(review, Reporter(1), Noon);
        var last = AddReport(review, Reporter(2), Noon.AddMinutes(1));

        var model = await service.GetAsync(review);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(model, Is.Not.Null);
            Assert.That(
                (model!.Id, model.StudyPlaceId, model.PlaceName, model.Rating, model.Comment, model.ReportsCount, model.LastReportId),
                Is.EqualTo((review, place, "Hall of A", 4, "Quiet and bright.", 2, last)));
            Assert.That(model.CreatedOnUtc, Is.EqualTo(Noon.Date));
            Assert.That(model.ModifiedOnUtc, Is.EqualTo(edited));
            Assert.That(model.ModifiedTicks, Is.EqualTo(edited.Ticks));
        }
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(9999)]
    public async Task GetAsync_ForAReviewThatDoesNotExist_IsNull(int id)
    {
        AddReport(review, Reporter(1), Noon);

        Assert.That(await service.GetAsync(id), Is.Null);
    }

    [Test]
    public async Task GetAsync_ForAReviewWithoutReports_IsNull()
    {
        Assert.That(await service.GetAsync(review), Is.Null);
        Assert.That(await service.GetDetailsAsync(review, 1), Is.Null);
    }

    [Test]
    public async Task GetDetailsAsync_ListsTheNewestReportsFirstWithTheirTexts()
    {
        AddReport(review, Reporter(1), Noon, ReviewReportReason.Spam, "Sells something.");
        var tieLow = AddReport(review, Reporter(2), Noon.AddHours(1), ReviewReportReason.Other);
        var tieHigh = AddReport(review, Reporter(3), Noon.AddHours(1), ReviewReportReason.Offensive, "Rude.");
        AddReport(review, Reporter(4), Noon.AddHours(-2), ReviewReportReason.Misleading);

        var details = await service.GetDetailsAsync(review, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tieHigh, Is.GreaterThan(tieLow));
            Assert.That(
                details!.Reports.Items.Select(r => (r.Reason, r.Details)),
                Is.EqualTo(new[]
                {
                    (ReviewReportReason.Offensive, (string?)"Rude."),
                    (ReviewReportReason.Other, null),
                    (ReviewReportReason.Spam, "Sells something."),
                    (ReviewReportReason.Misleading, null)
                }));
            Assert.That(details.Reports.Items.Select(r => r.CreatedOnUtc), Is.Ordered.Descending);
            Assert.That(details.Review.ReportsCount, Is.EqualTo(4));
            Assert.That(details.HasReportsBeforeEdit, Is.False);
        }
    }

    [Test]
    public async Task GetDetailsAsync_ShowsTenReportsOnAPage()
    {
        for (var number = 1; number <= 12; number++)
        {
            AddReport(review, Reporter(number), Noon.AddMinutes(number));
        }

        var first = await service.GetDetailsAsync(review, 1);
        var second = await service.GetDetailsAsync(review, 2);
        var beyond = await service.GetDetailsAsync(review, 7);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first!.Reports.Items, Has.Count.EqualTo(10));
            Assert.That(second!.Reports.Items, Has.Count.EqualTo(2));
            Assert.That(second.Reports.Items.Select(r => r.CreatedOnUtc), Is.EqualTo(new[] { Noon.AddMinutes(2), Noon.AddMinutes(1) }));
            Assert.That(beyond!.Reports.Pagination.CurrentPage, Is.EqualTo(2));
            Assert.That(first.Reports.Pagination.TotalItems, Is.EqualTo(12));
        }
    }

    [Test]
    public async Task GetDetailsAsync_SaysWhenTheReviewWasEditedAfterAReport()
    {
        var edited = Noon.AddHours(2);
        await context.Reviews.Where(r => r.Id == review).ExecuteUpdateAsync(s => s.SetProperty(r => r.ModifiedOnUtc, edited));
        AddReport(review, Reporter(1), Noon.AddHours(3));

        Assert.That((await service.GetDetailsAsync(review, 1))!.HasReportsBeforeEdit, Is.False);

        AddReport(review, Reporter(2), Noon.AddHours(1));

        Assert.That((await service.GetDetailsAsync(review, 1))!.HasReportsBeforeEdit, Is.True);
    }

    [Test]
    public async Task DismissAsync_RemovesTheReportsOfTheReviewOnly_AndKeepsTheReview()
    {
        var other = AddReview(database.AddPlace("Cafe of A", ownerId: UserA, isPublic: true).Id, UserB, 2, "Loud.");
        var edited = Noon.AddHours(1);
        await context.Reviews.Where(r => r.Id == review).ExecuteUpdateAsync(s => s.SetProperty(r => r.ModifiedOnUtc, edited));
        AddReport(review, Reporter(1), Noon);
        AddReport(review, UserA, Noon);
        AddReport(other, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        var ratings = await RatingsAsync();

        var result = await service.DismissAsync(review, seen);

        var kept = await StoredReviewsAsync();
        var reports = await StoredReportsAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewModerationResult.Success));
            Assert.That(reports.Select(r => r.ReviewId), Is.EqualTo(new[] { other }));
            Assert.That(kept.Select(r => (r.Id, r.UserId, r.Rating, r.Comment, r.CreatedOnUtc)), Is.EquivalentTo(new[]
            {
                (review, UserB, 4, "Quiet and bright.", Noon.Date),
                (other, UserB, 2, "Loud.", Noon.Date)
            }));
            Assert.That(kept.Single(r => r.Id == review).ModifiedOnUtc, Is.EqualTo(edited));
            Assert.That(await RatingsAsync(), Is.EqualTo(ratings));
            Assert.That(await service.GetAsync(review), Is.Null);
            Assert.That((await service.GetPageAsync(1)).Items.Select(i => i.Id), Is.EqualTo(new[] { other }));
        }
    }

    [Test]
    public async Task DismissAsync_LetsTheSameUsersReportTheReviewAgain()
    {
        AddReport(review, UserA, Noon);
        await service.DismissAsync(review, await SeenAsync(review));

        var again = await new ReviewReportService(context).CreateAsync(
            review, new ReviewReportFormViewModel { Reason = ReviewReportReason.Spam }, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(again, Is.EqualTo(ReviewReportResult.Success));
            Assert.That((await service.GetAsync(review))!.ReportsCount, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task DismissAsync_WhenAnotherReportArrivedSinceTheAdministratorLooked_DoesNothing()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        AddReport(review, Reporter(2), Noon.AddMinutes(1));

        var result = await service.DismissAsync(review, seen);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewModerationResult.Changed));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task DismissAsync_WhenTheReviewWasEditedSinceTheAdministratorLooked_DoesNothing()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        await new ReviewService(context).UpdateAsync(
            new ReviewEditViewModel { Id = review, Rating = 1, Comment = "Now rude." }, UserB);

        var result = await service.DismissAsync(review, seen);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewModerationResult.Changed));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task DismissAsync_WhenAReportWasRemovedSinceTheAdministratorLooked_DoesNothing()
    {
        AddReport(review, Reporter(1), Noon);
        AddReport(review, Reporter(2), Noon.AddMinutes(1));
        var seen = await SeenAsync(review);
        await context.ReviewReports.Where(r => r.ReporterId == Reporter(1)).ExecuteDeleteAsync();

        Assert.That(await service.DismissAsync(review, seen), Is.EqualTo(ReviewModerationResult.Changed));
        Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ModerationWithoutWhatTheAdministratorSaw_ChangesNothing()
    {
        AddReport(review, Reporter(1), Noon);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.DismissAsync(review, new ReviewModerationCheckViewModel()), Is.EqualTo(ReviewModerationResult.Changed));
            Assert.That(await service.DeleteAsync(review, new ReviewModerationCheckViewModel()), Is.EqualTo(ReviewModerationResult.Changed));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
        }
    }

    [TestCase(0)]
    [TestCase(-3)]
    [TestCase(9999)]
    public async Task ModerationOfAReviewThatDoesNotExist_IsNotFound(int id)
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.DismissAsync(id, seen), Is.EqualTo(ReviewModerationResult.NotFound));
            Assert.That(await service.DeleteAsync(id, seen), Is.EqualTo(ReviewModerationResult.NotFound));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task DismissingTwice_ChangesNothingTheSecondTime()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);

        var first = await service.DismissAsync(review, seen);
        var second = await service.DismissAsync(review, seen);

        Assert.That((first, second), Is.EqualTo((ReviewModerationResult.Success, ReviewModerationResult.NotFound)));
    }

    [Test]
    public async Task DeleteAsync_RemovesTheReviewAndItsReports_AndNothingElse()
    {
        var otherPlace = database.AddPlace("Cafe of A", ownerId: UserA, isPublic: true).Id;
        var other = AddReview(otherPlace, UserB, 2, "Loud.");
        var sibling = AddReview(place, Reporter(9), 2, "Another opinion.");
        AddReport(review, Reporter(1), Noon);
        AddReport(review, Reporter(2), Noon);
        AddReport(other, Reporter(1), Noon);
        AddReport(sibling, Reporter(1), Noon);
        var seen = await SeenAsync(review);

        var result = await service.DeleteAsync(review, seen);

        using var reading = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewModerationResult.Success));
            Assert.That((await StoredReviewsAsync()).Select(r => r.Id), Is.EquivalentTo(new[] { other, sibling }));
            Assert.That((await StoredReportsAsync()).Select(r => r.ReviewId), Is.EquivalentTo(new[] { other, sibling }));
            Assert.That(await reading.StudyPlaces.CountAsync(p => p.Id == place || p.Id == otherPlace), Is.EqualTo(2));
            Assert.That(await reading.Users.CountAsync(), Is.EqualTo(14));
        }
    }

    [Test]
    public async Task DeleteAsync_ChangesTheRatingAndTheCountOfThePlaceAtOnce()
    {
        AddReview(place, Reporter(9), 2, "Another opinion.");
        AddReport(review, Reporter(1), Noon);
        Assert.That(await RatingsAsync(), Is.EqualTo("Hall of A 3 2 | 3 2"));

        await service.DeleteAsync(review, await SeenAsync(review));

        Assert.That(await RatingsAsync(), Is.EqualTo("Hall of A 2 1 | 2 1"));
    }

    [Test]
    public async Task DeleteAsync_OfTheLastReview_LeavesAPlaceWithoutReviews()
    {
        AddReport(review, Reporter(1), Noon);

        await service.DeleteAsync(review, await SeenAsync(review));

        var reviews = await new ReviewService(context).GetForPlaceAsync(place, UserA, 1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RatingsAsync(), Is.EqualTo("Hall of A  0 |  0"));
            Assert.That(reviews.AverageRating, Is.Null);
            Assert.That(reviews.Items, Is.Empty);
        }
    }

    [Test]
    public async Task DeleteAsync_OfAReviewWithoutReports_IsRefused()
    {
        var unreported = AddReview(database.AddPlace("Calm hall", ownerId: UserA, isPublic: true).Id, UserB, 5, "Fine.");
        AddReport(review, Reporter(1), Noon);

        // Even with what an administrator saw on another review.
        var result = await service.DeleteAsync(unreported, await SeenAsync(review));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewModerationResult.NotFound));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task DeleteAsync_WhenTheReviewWasEditedSinceTheAdministratorLooked_KeepsIt()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        await new ReviewService(context).UpdateAsync(
            new ReviewEditViewModel { Id = review, Rating = 5, Comment = "Corrected, sorry." }, UserB);

        var result = await service.DeleteAsync(review, seen);

        var kept = (await StoredReviewsAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewModerationResult.Changed));
            Assert.That((kept.Rating, kept.Comment), Is.EqualTo((5, "Corrected, sorry.")));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task DeleteAsync_WhenAnotherReportArrivedSinceTheAdministratorLooked_KeepsTheReview()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        AddReport(review, Reporter(2), Noon.AddMinutes(1));

        Assert.That(await service.DeleteAsync(review, seen), Is.EqualTo(ReviewModerationResult.Changed));
        Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
    }

    [TestCase("Dismiss", "DELETE FROM \"ReviewReports\"")]
    [TestCase("Delete", "DELETE FROM \"Reviews\"")]
    public async Task TheReviewIsLockedAndNothingElse_BeforeItIsChecked(string action, string lastCommand)
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        var commands = new CommandList();
        await using var watched = database.CreateContext(commands);
        var watchedService = new ReviewModerationService(watched);

        var result = action == "Dismiss"
            ? await watchedService.DismissAsync(review, seen)
            : await watchedService.DeleteAsync(review, seen);

        var lockAt = commands.Commands.FindIndex(c => c.StartsWith("UPDATE \"Reviews\""));
        var afterTheLock = commands.Commands.Skip(lockAt).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewModerationResult.Success));
            Assert.That(lockAt, Is.GreaterThanOrEqualTo(0));
            Assert.That(afterTheLock, Has.Count.EqualTo(3));
            Assert.That(afterTheLock[1], Does.StartWith("SELECT"));
            Assert.That(afterTheLock[2], Does.StartWith(lastCommand));
            // Nothing after the lock reads, joins or changes a place. The place is only checked before it.
            Assert.That(afterTheLock, Has.None.Contain("StudyPlaces"));
        }
    }

    [Test]
    public async Task TheValuesToCompare_AreReadFromTheReviewAndItsReportsOnly()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        var commands = new CommandList();
        await using var watched = database.CreateContext(commands);

        await new ReviewModerationService(watched).DismissAsync(review, seen);

        var check = commands.Commands.Single(c => c.StartsWith("SELECT") && !c.Contains("StudyPlaces"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(check, Does.Contain("\"Reviews\"").And.Contain("\"ReviewReports\""));
            Assert.That(check, Does.Not.Contain("Comment"));
        }
    }

    [Test]
    public async Task ReviewsOfPrivatePlaces_AreNeitherListedNorShownNorModerated()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        MakePrivate(place);

        var page = await service.GetPageAsync(1);
        var dismissed = await service.DismissAsync(review, seen);
        var deleted = await service.DeleteAsync(review, seen);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page.Items, Is.Empty);
            Assert.That(page.Pagination.TotalItems, Is.Zero);
            Assert.That(await service.GetAsync(review), Is.Null);
            Assert.That(await service.GetDetailsAsync(review, 1), Is.Null);
            Assert.That(dismissed, Is.EqualTo(ReviewModerationResult.NotFound));
            Assert.That(deleted, Is.EqualTo(ReviewModerationResult.NotFound));
            Assert.That(await StoredReviewsAsync(), Has.Count.EqualTo(1));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task TheCheckOfTheSnapshot_RefusesMissingValues()
    {
        AddReport(review, Reporter(1), Noon);

        var result = await service.DismissAsync(review, new ReviewModerationCheckViewModel());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewModerationResult.Changed));
            Assert.That(await StoredReportsAsync(), Has.Count.EqualTo(1));
        }
    }

    private void MakePrivate(int placeId)
    {
        using var setup = database.CreateContext();
        setup.StudyPlaces.Where(p => p.Id == placeId).ExecuteUpdate(s => s.SetProperty(p => p.IsPublic, false));
    }

    [Test]
    public async Task Moderation_WhenTheAuthorDeletesTheReviewJustBefore_IsNotFound()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        var interceptor = new BeforeCommandInterceptor(
            "UPDATE \"Reviews\"",
            command => BeforeCommandInterceptor.Execute(command, $"DELETE FROM Reviews WHERE Id = {review}"));
        await using var watched = database.CreateContext(interceptor);

        var result = await new ReviewModerationService(watched).DeleteAsync(review, seen);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(interceptor.HasRun, Is.True);
            Assert.That(result, Is.EqualTo(ReviewModerationResult.NotFound));
        }
    }

    [Test]
    public async Task Moderation_WhenTheAuthorEditsTheReviewJustBefore_AsksToLookAgain()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        var interceptor = new BeforeCommandInterceptor(
            "UPDATE \"Reviews\"",
            command => BeforeCommandInterceptor.Execute(
                command, $"UPDATE Reviews SET Comment = 'Edited', ModifiedOnUtc = '2026-03-05' WHERE Id = {review}"));
        await using var watched = database.CreateContext(interceptor);

        var result = await new ReviewModerationService(watched).DeleteAsync(review, seen);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(interceptor.HasRun, Is.True);
            Assert.That(result, Is.EqualTo(ReviewModerationResult.Changed));
        }
    }

    [Test]
    public async Task Moderation_WhenAnotherAdministratorDismissedJustBefore_IsNotFound()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        var interceptor = new BeforeCommandInterceptor(
            "UPDATE \"Reviews\"",
            command => BeforeCommandInterceptor.Execute(command, "DELETE FROM ReviewReports"));
        await using var watched = database.CreateContext(interceptor);

        var result = await new ReviewModerationService(watched).DeleteAsync(review, seen);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(interceptor.HasRun, Is.True);
            Assert.That(result, Is.EqualTo(ReviewModerationResult.NotFound));
        }
    }

    [Test]
    public async Task Moderation_WhenAnotherReportArrivesJustBeforeTheCheck_AsksToLookAgain()
    {
        AddReport(review, Reporter(1), Noon);
        var seen = await SeenAsync(review);
        var interceptor = new BeforeCommandInterceptor(
            "SELECT",
            command => BeforeCommandInterceptor.Execute(
                command, $"INSERT INTO ReviewReports (ReviewId, ReporterId, Reason, CreatedOnUtc) VALUES ({review}, '{Reporter(2)}', 1, '2026-03-05')"));
        await using var watched = database.CreateContext(interceptor);

        var result = await new ReviewModerationService(watched).DismissAsync(review, seen);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(interceptor.HasRun, Is.True);
            Assert.That(result, Is.EqualTo(ReviewModerationResult.Changed));
        }
    }

    private static string Reporter(int number) => $"reporter-{number}";

    private int AddReview(int placeId, string userId, int rating, string comment)
    {
        using var setup = database.CreateContext();
        var added = new Review { StudyPlaceId = placeId, UserId = userId, Rating = rating, Comment = comment, CreatedOnUtc = Noon.Date };
        setup.Reviews.Add(added);
        setup.SaveChanges();

        return added.Id;
    }

    private int AddReport(
        int reviewId, string reporterId, DateTime createdOnUtc,
        ReviewReportReason reason = ReviewReportReason.Spam, string? details = null)
    {
        using var setup = database.CreateContext();
        var added = new ReviewReport
        {
            ReviewId = reviewId,
            ReporterId = reporterId,
            Reason = reason,
            Details = details,
            CreatedOnUtc = createdOnUtc
        };
        setup.ReviewReports.Add(added);
        setup.SaveChanges();

        return added.Id;
    }

    // What the confirmation page of the administrator carries back.
    private async Task<ReviewModerationCheckViewModel> SeenAsync(int reviewId)
    {
        var model = (await service.GetAsync(reviewId))!;

        return new ReviewModerationCheckViewModel
        {
            SeenReportsCount = model.ReportsCount,
            SeenLastReportId = model.LastReportId,
            SeenModifiedTicks = model.ModifiedTicks
        };
    }

    private async Task<List<Review>> StoredReviewsAsync()
    {
        using var reading = database.CreateContext();

        return await reading.Reviews.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
    }

    private async Task<List<ReviewReport>> StoredReportsAsync()
    {
        using var reading = database.CreateContext();

        return await reading.ReviewReports.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
    }

    // What the public list of places and the reviews of the place show.
    private async Task<string> RatingsAsync()
    {
        var places = await new StudyPlaceService(context)
            .GetPageAsync(new StudyPlaceFilter { Sort = PlaceSort.HighestRated, Search = "Hall of A" }, UserA, 1);
        var reviews = await new ReviewService(context).GetForPlaceAsync(place, UserA, 1);

        return string.Join(";", places.Items.Select(p => $"{p.Name} {p.AverageRating} {p.ReviewsCount}"))
            + $" | {reviews.AverageRating} {reviews.Pagination.TotalItems}";
    }
}
