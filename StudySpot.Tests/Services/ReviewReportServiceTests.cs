using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.ReviewReports;
using StudySpot.ViewModels.Reviews;
using StudySpot.ViewModels.StudyPlaces;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class ReviewReportServiceTests
{
    // Writes the report, as another request of the same user would.
    private const string InsertReport =
        "INSERT INTO ReviewReports (ReviewId, ReporterId, Reason, CreatedOnUtc) VALUES ({0}, {1}, 1, '2026-03-01')";

    private const string UserC = "user-c";

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private ReviewReportService service = null!;

    private int placeOfA;
    private int reviewOfB;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new ReviewReportService(context);

        using (var setup = database.CreateContext())
        {
            setup.Users.Add(new ApplicationUser { Id = UserC, UserName = UserC });
            setup.SaveChanges();
        }

        placeOfA = database.AddPlace("Hall of A", isPublic: true).Id;
        reviewOfB = AddReview(placeOfA, UserB, 4, "Quiet and bright.");
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [TestCase(UserA)]
    [TestCase(UserC)]
    public async Task CreateAsync_ByTheOwnerOfThePlaceOrAnotherUser_StoresTheReport(string reporter)
    {
        var before = DateTime.UtcNow;

        var result = await service.CreateAsync(reviewOfB, Form(ReviewReportReason.Offensive, "  Rude words. "), reporter);

        var stored = (await StoredAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewReportResult.Success));
            Assert.That(
                (stored.ReviewId, stored.ReporterId, stored.Reason, stored.Details),
                Is.EqualTo((reviewOfB, reporter, ReviewReportReason.Offensive, "Rude words.")));
            Assert.That(stored.CreatedOnUtc, Is.InRange(before, DateTime.UtcNow));
        }
    }

    [TestCaseSource(nameof(Reasons))]
    public async Task CreateAsync_WithEveryReason_StoresItsNumber(ReviewReportReason reason)
    {
        await service.CreateAsync(reviewOfB, Form(reason), UserA);

        var stored = await context.Database
            .SqlQueryRaw<int>("SELECT Reason AS Value FROM ReviewReports")
            .ToListAsync();
        Assert.That(stored, Is.EqualTo(new[] { (int)reason }));
    }

    [Test]
    public async Task CreateAsync_WithoutDetails_StoresNone()
    {
        await service.CreateAsync(reviewOfB, Form(details: " \r\n\t "), UserA);

        Assert.That((await StoredAsync()).Single().Details, Is.Null);
    }

    [Test]
    public void TheReasons_KeepTheNumbersOfTheDatabase()
    {
        Assert.That(Reasons.Select(r => ((int)r, r.ToString())), Is.EqualTo(new[]
        {
            (1, "Spam"), (2, "Offensive"), (3, "Misleading"), (4, "Irrelevant"), (5, "Other")
        }));
    }

    [Test]
    public async Task CreateAsync_ForTheOwnReview_StoresNothing()
    {
        var result = await service.CreateAsync(reviewOfB, Form(), UserB);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewReportResult.OwnReview));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task CreateAsync_Twice_KeepsTheFirstReport()
    {
        await service.CreateAsync(reviewOfB, Form(ReviewReportReason.Spam, "First."), UserA);

        var second = await service.CreateAsync(reviewOfB, Form(ReviewReportReason.Other, "Second."), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.EqualTo(ReviewReportResult.AlreadyReported));
            Assert.That((await StoredAsync()).Select(r => r.Details), Is.EqualTo(new[] { "First." }));
        }
    }

    [Test]
    public async Task CreateAsync_ByDifferentUsers_KeepsEveryReport()
    {
        var first = await service.CreateAsync(reviewOfB, Form(), UserA);
        var second = await service.CreateAsync(reviewOfB, Form(), UserC);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(new[] { first, second }, Is.All.EqualTo(ReviewReportResult.Success));
            Assert.That((await StoredAsync()).Select(r => r.ReporterId), Is.EquivalentTo(new[] { UserA, UserC }));
        }
    }

    [Test]
    public async Task AReviewThatIsMissingOrOfAPrivatePlace_CannotBeReported()
    {
        // The application keeps a reviewed place public. The rule holds for the data itself too.
        var hidden = AddReview(database.AddPlace("Private of A").Id, UserB, 5, "Should not be here.");

        using (Assert.EnterMultipleScope())
        {
            foreach (var id in new[] { hidden, 9999, 0, -1 })
            {
                Assert.That(await service.CheckAsync(id, UserA), Is.EqualTo((ReviewReportResult.ReviewNotFound, (ReviewReportFormViewModel?)null)));
                Assert.That(await service.CreateAsync(id, Form(), UserA), Is.EqualTo(ReviewReportResult.ReviewNotFound));
            }

            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [TestCase(null)]
    [TestCase("")]
    public void CreateAsync_WithoutAUser_Throws(string? userId)
    {
        Assert.That(
            async () => await service.CreateAsync(reviewOfB, Form(), userId!),
            Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public async Task CheckAsync_DescribesTheReviewAndTheStateOfTheUser()
    {
        var (first, form) = await service.CheckAsync(reviewOfB, UserA);
        await service.CreateAsync(reviewOfB, Form(), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(ReviewReportResult.Success));
            Assert.That(
                (form!.ReviewId, form.StudyPlaceId, form.PlaceName, form.ReviewRating, form.ReviewComment),
                Is.EqualTo((reviewOfB, placeOfA, "Hall of A", 4, "Quiet and bright.")));
            Assert.That((await service.CheckAsync(reviewOfB, UserA)).Result, Is.EqualTo(ReviewReportResult.AlreadyReported));
            Assert.That((await service.CheckAsync(reviewOfB, UserB)).Result, Is.EqualTo(ReviewReportResult.OwnReview));
            Assert.That((await service.CheckAsync(reviewOfB, UserC)).Result, Is.EqualTo(ReviewReportResult.Success));
        }
    }

    [Test]
    public async Task CreateAsync_LocksOnlyTheReviewBeforeLookingForAnEarlierReport()
    {
        var commands = new CommandList();
        await using var watched = database.CreateContext(commands);

        await new ReviewReportService(watched).CreateAsync(reviewOfB, Form(), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(commands.Commands[0], Does.StartWith("SELECT"));
            Assert.That(commands.Commands[1], Does.StartWith("UPDATE \"Reviews\""));
            Assert.That(commands.Commands[2], Does.StartWith("SELECT"));
            Assert.That(commands.Commands.Skip(1), Has.None.Contain("StudyPlaces"));
        }
    }

    [Test]
    public async Task CreateAsync_WhenTheReviewIsDeletedJustBefore_ReportsNothing()
    {
        var interceptor = new BeforeCommandInterceptor(
            "UPDATE \"Reviews\"",
            command => BeforeCommandInterceptor.Execute(command, $"DELETE FROM Reviews WHERE Id = {reviewOfB}"));
        await using var watched = database.CreateContext(interceptor);

        var result = await new ReviewReportService(watched).CreateAsync(reviewOfB, Form(), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(interceptor.HasRun, Is.True);
            Assert.That(result, Is.EqualTo(ReviewReportResult.ReviewNotFound));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    // The locks prevent both cases on SQL Server. The database still refuses the report if they ever do not.
    [Test]
    public async Task CreateAsync_WhenTheUniqueIndexRefusesTheReport_SaysItIsAlreadyReported()
    {
        await using var watched = database.CreateContext(new BeforeSaving(
            saving => saving.Database.ExecuteSqlRawAsync(InsertReport, reviewOfB, UserA)));

        var result = await new ReviewReportService(watched).CreateAsync(reviewOfB, Form(), UserA);

        Assert.That(result, Is.EqualTo(ReviewReportResult.AlreadyReported));
    }

    [Test]
    public async Task CreateAsync_WhenTheForeignKeyRefusesTheReport_SaysTheReviewIsGone()
    {
        await using var watched = database.CreateContext(new BeforeSaving(
            saving => saving.Database.ExecuteSqlRawAsync("DELETE FROM Reviews WHERE Id = {0}", reviewOfB)));

        var result = await new ReviewReportService(watched).CreateAsync(reviewOfB, Form(), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(ReviewReportResult.ReviewNotFound));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task CreateAsync_WhenSavingFailsForAnotherReason_DoesNotHideIt()
    {
        await using var watched = database.CreateContext(new BeforeSaving(
            _ => throw new DbUpdateException("The disk is full.")));

        Assert.That(
            async () => await new ReviewReportService(watched).CreateAsync(reviewOfB, Form(), UserA),
            Throws.InstanceOf<DbUpdateException>().With.Message.EqualTo("The disk is full."));
        Assert.That(await StoredAsync(), Is.Empty);
    }

    [TestCase(0)]
    [TestCase(6)]
    [TestCase(-1)]
    public void Database_RefusesAnUndefinedReason(int reason)
    {
        Assert.That(
            () => AddReport(reviewOfB, UserA, (ReviewReportReason)reason),
            Throws.InstanceOf<DbUpdateException>().With.InnerException.Message.Contains("CK_ReviewReports_Reason"));
    }

    [Test]
    public void Database_RefusesASecondReportOfTheSameUser()
    {
        AddReport(reviewOfB, UserA);

        Assert.That(
            () => AddReport(reviewOfB, UserA, ReviewReportReason.Other),
            Throws.InstanceOf<DbUpdateException>().With.InnerException.InstanceOf<SqliteException>()
                .And.InnerException.Message.Contains("UNIQUE"));
    }

    [TestCase(9999, UserA)]
    [TestCase(0, "nobody")]
    public void Database_RefusesAReportWithoutItsReviewOrReporter(int reviewId, string reporter)
    {
        Assert.That(
            () => AddReport(reviewId == 0 ? reviewOfB : reviewId, reporter),
            Throws.InstanceOf<DbUpdateException>().With.InnerException.Message.Contains("FOREIGN KEY"));
    }

    [Test]
    public async Task DeletingTheReview_IsNotStoppedByReportsAndRemovesThem()
    {
        AddReport(reviewOfB, UserA);
        AddReport(reviewOfB, UserC);
        var other = AddReview(placeOfA, UserC, 2, "Too loud.");
        AddReport(other, UserA);

        var placeId = await new ReviewService(context).DeleteAsync(reviewOfB, UserB);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(placeId, Is.EqualTo(placeOfA));
            Assert.That((await StoredAsync()).Select(r => r.ReviewId), Is.EqualTo(new[] { other }));
        }
    }

    [Test]
    public async Task DeletingAReportOrItsReporter_KeepsTheReview()
    {
        AddReport(reviewOfB, UserA);
        AddReport(reviewOfB, UserC);

        await context.ReviewReports.Where(r => r.ReporterId == UserA).ExecuteDeleteAsync();
        await context.Users.Where(u => u.Id == UserC).ExecuteDeleteAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await StoredAsync(), Is.Empty);
            Assert.That(await context.Reviews.CountAsync(), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task EditingTheReview_KeepsItsReports()
    {
        AddReport(reviewOfB, UserA);

        await new ReviewService(context).UpdateAsync(
            new ReviewEditViewModel { Id = reviewOfB, Rating = 1, Comment = "Changed afterwards." }, UserB);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await StoredAsync()).Select(r => r.ReviewId), Is.EqualTo(new[] { reviewOfB }));
            Assert.That((await service.CheckAsync(reviewOfB, UserA)).Result, Is.EqualTo(ReviewReportResult.AlreadyReported));
        }
    }

    [Test]
    public async Task Reporting_ChangesNeitherTheReviewNorRatingsCountsOrOrder()
    {
        var second = database.AddPlace("Second hall", isPublic: true).Id;
        AddReview(second, UserB, 3, "Just fine.");
        var before = await RatingsAsync();

        await service.CreateAsync(reviewOfB, Form(), UserA);
        await service.CreateAsync(reviewOfB, Form(), UserC);

        var review = await context.Reviews.AsNoTracking().SingleAsync(r => r.Id == reviewOfB);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RatingsAsync(), Is.EqualTo(before));
            Assert.That(
                (review.Rating, review.Comment, review.ModifiedOnUtc),
                Is.EqualTo((4, "Quiet and bright.", (DateTime?)null)));
        }
    }

    [Test]
    public async Task TheReviewList_TellsOnlyTheUsersOwnReports()
    {
        var other = AddReview(placeOfA, UserC, 2, "Too loud.");
        AddReport(reviewOfB, UserA);
        var reviews = new ReviewService(context);

        var ofReporter = await reviews.GetForPlaceAsync(placeOfA, UserA, 1);
        var ofAuthor = await reviews.GetForPlaceAsync(placeOfA, UserC, 1);
        var ofVisitor = await reviews.GetForPlaceAsync(placeOfA, null, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                ofReporter.Items.Select(r => (r.Id, r.IsReported)),
                Is.EquivalentTo(new[] { (reviewOfB, true), (other, false) }));
            Assert.That(ofAuthor.Items.Select(r => r.IsReported), Is.All.False);
            Assert.That(ofVisitor.Items.Select(r => r.IsReported), Is.All.False);
        }
    }

    [Test]
    public async Task TheReviewList_NeedsNoMoreQueriesForMoreReviews()
    {
        AddReport(reviewOfB, UserA);
        var one = await CountQueriesAsync();

        AddReport(AddReview(placeOfA, UserC, 2, "Too loud."), UserA);
        var two = await CountQueriesAsync();

        Assert.That(two, Is.EqualTo(one));
    }

    private static ReviewReportReason[] Reasons => Enum.GetValues<ReviewReportReason>();

    private static ReviewReportFormViewModel Form(
        ReviewReportReason reason = ReviewReportReason.Spam, string? details = null)
        => new() { Reason = reason, Details = details };

    private int AddReview(int placeId, string userId, int rating, string comment)
    {
        using var setup = database.CreateContext();
        var review = new Review
        {
            StudyPlaceId = placeId,
            UserId = userId,
            Rating = rating,
            Comment = comment,
            CreatedOnUtc = new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc)
        };
        setup.Reviews.Add(review);
        setup.SaveChanges();

        return review.Id;
    }

    private void AddReport(int reviewId, string reporterId, ReviewReportReason reason = ReviewReportReason.Spam)
    {
        using var setup = database.CreateContext();
        setup.ReviewReports.Add(new ReviewReport
        {
            ReviewId = reviewId,
            ReporterId = reporterId,
            Reason = reason,
            CreatedOnUtc = DateTime.UtcNow
        });
        setup.SaveChanges();
    }

    private async Task<List<ReviewReport>> StoredAsync()
    {
        using var reading = database.CreateContext();

        return await reading.ReviewReports.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
    }

    // The list of places from the best rated, with what it shows about the reviews.
    private async Task<string> RatingsAsync()
    {
        var places = await new StudyPlaceService(context)
            .GetPageAsync(new StudyPlaceFilter { Sort = PlaceSort.HighestRated }, UserA, 1);
        var reviews = await new ReviewService(context).GetForPlaceAsync(placeOfA, UserA, 1);

        return string.Join(";", places.Items.Select(p => $"{p.Name} {p.AverageRating} {p.ReviewsCount}"))
            + $" | {reviews.AverageRating} {reviews.Pagination.TotalItems}";
    }

    private async Task<int> CountQueriesAsync()
    {
        var counter = new QueryCounter();
        await using var watched = database.CreateContext(counter);

        await new ReviewService(watched).GetForPlaceAsync(placeOfA, UserA, 1);

        return counter.Count;
    }

    // Stands for another request that gets in after the checks, just before the report is saved.
    private sealed class BeforeSaving : SaveChangesInterceptor
    {
        private readonly Func<DbContext, Task> action;

        public BeforeSaving(Func<DbContext, Task> action)
        {
            this.action = action;
        }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await action(eventData.Context!);

            return result;
        }
    }
}
