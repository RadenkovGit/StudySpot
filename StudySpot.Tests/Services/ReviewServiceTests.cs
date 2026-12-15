using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.Reviews;
using StudySpot.ViewModels.StudyPlaces;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class ReviewServiceTests
{
    private static readonly DateTime FirstMoment = new(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private ReviewService service = null!;
    private StudyPlaceService places = null!;

    private int publicOfA;
    private int privateOfA;
    private int publicOfB;
    private int privateOfB;
    private int ownerlessPublic;
    private int ownerlessPrivate;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new ReviewService(context);
        places = new StudyPlaceService(context);

        publicOfA = database.AddPlace("Public of A", isPublic: true).Id;
        privateOfA = database.AddPlace("Private of A").Id;
        publicOfB = database.AddPlace("Public of B", ownerId: UserB, isPublic: true).Id;
        privateOfB = database.AddPlace("Private of B", ownerId: UserB).Id;
        ownerlessPublic = database.AddPlace("Sample", ownerId: null, isPublic: true).Id;
        ownerlessPrivate = database.AddPlace("Legacy", ownerId: null).Id;
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task CreateAsync_ForAPublicPlaceOfAnotherUserOrASample_StoresTheReview()
    {
        var before = DateTime.UtcNow;

        var first = await service.CreateAsync(publicOfB, Form(4, "Quiet and bright."), UserA);
        var second = await service.CreateAsync(ownerlessPublic, Form(2, "Too loud."), UserA);

        var stored = await StoredAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new[] { first, second }, Is.All.EqualTo(ReviewCreateResult.Success));
            Assert.That(
                stored.Select(r => (r.StudyPlaceId, r.UserId, r.Rating, r.Comment)),
                Is.EquivalentTo(new[]
                {
                    (publicOfB, UserA, 4, "Quiet and bright."),
                    (ownerlessPublic, UserA, 2, "Too loud.")
                }));
            Assert.That(stored.Select(r => r.CreatedOnUtc), Is.All.InRange(before, DateTime.UtcNow));
            Assert.That(stored.Select(r => r.ModifiedOnUtc), Is.All.Null);
        }
    }

    [Test]
    public async Task CreateAsync_ForAPlaceThatCannotBeReviewed_StoresNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var placeId in new[] { publicOfA, privateOfA })
            {
                Assert.That(await service.CreateAsync(placeId, Form(), UserA), Is.EqualTo(ReviewCreateResult.OwnPlace));
            }

            foreach (var placeId in new[] { privateOfB, ownerlessPrivate, 999 })
            {
                Assert.That(await service.CreateAsync(placeId, Form(), UserA), Is.EqualTo(ReviewCreateResult.PlaceNotFound));
            }

            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task CreateAsync_Twice_KeepsTheFirstReview()
    {
        await service.CreateAsync(publicOfB, Form(5, "Great place."), UserA);

        var second = await service.CreateAsync(publicOfB, Form(1, "Changed my mind."), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.EqualTo(ReviewCreateResult.AlreadyReviewed));
            Assert.That((await StoredAsync()).Select(r => r.Comment), Is.EqualTo(new[] { "Great place." }));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    public void CreateAsync_WithoutAUser_Throws(string? userId)
    {
        Assert.That(
            async () => await service.CreateAsync(publicOfB, Form(), userId!),
            Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public async Task CheckCreateAsync_NamesOnlyPlacesTheUserCanSee()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                await service.CheckCreateAsync(publicOfB, UserA),
                Is.EqualTo((ReviewCreateResult.Success, "Public of B")));
            Assert.That(
                await service.CheckCreateAsync(privateOfB, UserA),
                Is.EqualTo((ReviewCreateResult.PlaceNotFound, (string?)null)));
        }
    }

    [Test]
    public async Task GetOwnAsync_ReturnsOnlyTheUsersOwnReview()
    {
        var id = AddReview(publicOfB, UserA, 3, "Average desk.");

        var own = await service.GetOwnAsync(id, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                (own!.Id, own.StudyPlaceId, own.PlaceName, own.Rating, own.Comment),
                Is.EqualTo((id, publicOfB, "Public of B", (int?)3, "Average desk.")));
            Assert.That(await service.GetOwnAsync(id, UserB), Is.Null);
            Assert.That(await service.GetOwnAsync(999, UserA), Is.Null);
        }
    }

    [Test]
    public async Task UpdateAsync_ChangesOnlyTheRatingCommentAndModificationTime()
    {
        var id = AddReview(publicOfB, UserA, 3, "Average desk.");
        var before = DateTime.UtcNow;

        var placeId = await service.UpdateAsync(
            new ReviewEditViewModel { Id = id, Rating = 5, Comment = "Much better now.", StudyPlaceId = privateOfB },
            UserA);

        var review = (await StoredAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(placeId, Is.EqualTo(publicOfB));
            Assert.That((review.Rating, review.Comment), Is.EqualTo((5, "Much better now.")));
            Assert.That((review.UserId, review.StudyPlaceId), Is.EqualTo((UserA, publicOfB)));
            Assert.That(review.CreatedOnUtc, Is.EqualTo(FirstMoment));
            Assert.That(review.ModifiedOnUtc, Is.InRange(before, DateTime.UtcNow));
        }
    }

    [Test]
    public async Task UpdateAndDeleteAsync_LeaveTheReviewsOfOthers()
    {
        var id = AddReview(publicOfB, UserA, 3, "Average desk.");

        var updated = await service.UpdateAsync(new ReviewEditViewModel { Id = id, Rating = 1, Comment = "Hijacked" }, UserB);
        var deleted = await service.DeleteAsync(id, UserB);
        var missing = await service.DeleteAsync(999, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(new[] { updated, deleted, missing }, Is.All.Null);
            Assert.That((await StoredAsync()).Select(r => (r.Rating, r.Comment)), Is.EqualTo(new[] { (3, "Average desk.") }));
        }
    }

    [Test]
    public async Task DeleteAsync_RemovesTheReviewAndAllowsANewOne()
    {
        var id = AddReview(publicOfB, UserA, 3, "Average desk.");

        var placeId = await service.DeleteAsync(id, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(placeId, Is.EqualTo(publicOfB));
            Assert.That(await StoredAsync(), Is.Empty);
            Assert.That(await service.CreateAsync(publicOfB, Form(), UserA), Is.EqualTo(ReviewCreateResult.Success));
        }
    }

    [Test]
    public async Task Averages_FollowEveryChange()
    {
        AddUser("user-c");
        var observed = new List<(double?, int)>();

        async Task ObserveAsync()
        {
            var reviews = await service.GetForPlaceAsync(ownerlessPublic, null, 1);
            observed.Add((reviews.AverageRating, reviews.Pagination.TotalItems));
        }

        await ObserveAsync();
        await service.CreateAsync(ownerlessPublic, Form(5), UserA);
        await ObserveAsync();
        await service.CreateAsync(ownerlessPublic, Form(4), UserB);
        await ObserveAsync();
        await service.CreateAsync(ownerlessPublic, Form(4), "user-c");
        await ObserveAsync();
        var own = (await service.GetForPlaceAsync(ownerlessPublic, UserA, 1)).UserReviewId!.Value;
        await service.UpdateAsync(new ReviewEditViewModel { Id = own, Rating = 1, Comment = "Changed" }, UserA);
        await ObserveAsync();
        await service.DeleteAsync(own, UserA);
        await ObserveAsync();

        Assert.That(observed, Is.EqualTo(new (double?, int)[]
        {
            (null, 0), (5, 1), (4.5, 2), (13.0 / 3, 3), (3, 3), (4, 2)
        }));
    }

    [Test]
    public async Task GetForPlaceAsync_PagesTheNewestFirst()
    {
        for (var number = 0; number < 9; number++)
        {
            AddReview(ownerlessPublic, AddUser($"reader-{number}"), 3, $"Review {number}", number);
        }

        // Two reviews from the same moment: the one added later comes first.
        AddReview(ownerlessPublic, UserA, 3, "Tie first", minute: 30);
        AddReview(ownerlessPublic, UserB, 3, "Tie second", minute: 30);

        var first = await service.GetForPlaceAsync(ownerlessPublic, UserA, 1);
        var last = await service.GetForPlaceAsync(ownerlessPublic, UserA, 99);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                first.Items.Select(r => r.Comment).Take(3),
                Is.EqualTo(new[] { "Tie second", "Tie first", "Review 8" }));
            Assert.That(first.Items, Has.Count.EqualTo(10));
            Assert.That(last.Pagination.CurrentPage, Is.EqualTo(2));
            Assert.That(last.Items.Select(r => r.Comment), Is.EqualTo(new[] { "Review 0" }));
            Assert.That(first.Items.Where(r => r.IsOwn).Select(r => r.Comment), Is.EqualTo(new[] { "Tie first" }));
            // The user's review is known on every page, so it can be edited from any of them.
            Assert.That(last.UserReviewId, Is.EqualTo(first.UserReviewId).And.Not.Null);
        }
    }

    [Test]
    public async Task GetForPlaceAsync_OffersToReviewOnlyWhenItIsAllowed()
    {
        AddReview(ownerlessPublic, UserA, 3, "Done already");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await service.GetForPlaceAsync(publicOfB, UserA, 1)).CanReview, Is.True);
            Assert.That((await service.GetForPlaceAsync(publicOfB, null, 1)).CanReview, Is.False);
            Assert.That((await service.GetForPlaceAsync(publicOfA, UserA, 1)).CanReview, Is.False);
            Assert.That((await service.GetForPlaceAsync(ownerlessPublic, UserA, 1)).CanReview, Is.False);
            Assert.That((await service.GetForPlaceAsync(privateOfB, UserA, 1)).CanReview, Is.False);
        }
    }

    [Test]
    public async Task GetForPlaceAsync_ShowsNothingOfAPrivatePlace()
    {
        // The application never leaves a review on a private place; this one is written directly.
        AddReview(privateOfB, UserA, 5, "Hidden words");

        var reviews = await service.GetForPlaceAsync(privateOfB, null, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reviews.Items, Is.Empty);
            Assert.That(reviews.AverageRating, Is.Null);
            Assert.That(reviews.Pagination.TotalItems, Is.Zero);
        }
    }

    [Test]
    public async Task PlaceList_CarriesTheAverageAndNumberOfReviews()
    {
        AddReview(publicOfB, UserA, 5, "Great place");
        AddReview(publicOfB, AddUser("user-c"), 2, "Not for me");

        var list = await places.GetAllAsync(null, null, UserA);

        using (Assert.EnterMultipleScope())
        {
            var reviewed = list.Single(p => p.Id == publicOfB);
            Assert.That((reviewed.AverageRating, reviewed.ReviewsCount), Is.EqualTo(((double?)3.5, 2)));
            var others = list.Where(p => p.Id != publicOfB);
            Assert.That(others.Select(p => (p.AverageRating, p.ReviewsCount)), Is.All.EqualTo(((double?)null, 0)));
        }
    }

    [TestCase(0, "Long enough")]
    [TestCase(6, "Long enough")]
    [TestCase(3, "abcd")]
    [TestCase(3, "")]
    [TestCase(3, "          ")]
    [TestCase(3, "  abcd  ")]
    public void Database_RefusesInvalidReviews(int rating, string comment)
    {
        Assert.That(() => AddReview(publicOfB, UserA, rating, comment), Throws.InstanceOf<DbUpdateException>());
    }

    [TestCase(1, "12345")]
    [TestCase(5, "a\n\n\nb")]
    public void Database_AcceptsReviewsAtTheLimits(int rating, string comment)
    {
        Assert.That(() => AddReview(publicOfB, UserA, rating, comment), Throws.Nothing);
    }

    [Test]
    public void Database_RefusesASecondReviewOfTheSameUser()
    {
        AddReview(publicOfB, UserA, 3, "First one");

        Assert.That(() => AddReview(publicOfB, UserA, 4, "Second one"), Throws.InstanceOf<DbUpdateException>());
    }

    [Test]
    public async Task Database_NeverDeletesReviewsTogetherWithAPlaceOrUser()
    {
        var reviewer = AddUser("user-c");
        AddReview(ownerlessPublic, reviewer, 3, "Stays here");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                async () => await context.StudyPlaces.Where(p => p.Id == ownerlessPublic).ExecuteDeleteAsync(),
                Throws.Exception);
            Assert.That(
                async () => await context.Users.Where(u => u.Id == reviewer).ExecuteDeleteAsync(),
                Throws.Exception);
            Assert.That(await StoredAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task HidingOrDeletingAReviewedPlace_IsRefusedAndChangesNothing()
    {
        database.AddSession(publicOfA, new DateOnly(2026, 3, 1));
        context.Favorites.Add(new Favorite { UserId = UserB, StudyPlaceId = publicOfA });
        await context.SaveChangesAsync();
        AddReview(publicOfA, UserB, 4, "Worth a visit");

        var hidden = await places.UpdateAsync(Edit(publicOfA, isPublic: false), UserA);
        var deleted = await places.DeleteAsync(publicOfA, UserA);
        var confirmation = await places.GetForDeleteAsync(publicOfA, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(new[] { hidden, deleted }, Is.All.EqualTo(StudyPlaceChangeResult.Reviewed));
            Assert.That(confirmation!.HasReviews, Is.True);
            Assert.That(confirmation.IsUsedByOthers, Is.False);

            var place = await context.StudyPlaces.AsNoTracking().SingleAsync(p => p.Id == publicOfA);
            Assert.That((place.IsPublic, place.Name), Is.EqualTo((true, "Public of A")));
            Assert.That(await context.StudySessions.CountAsync(), Is.EqualTo(1));
            Assert.That(await context.Favorites.CountAsync(), Is.EqualTo(1));
            Assert.That(await StoredAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AReviewedPlace_CanStillBeRenamedWhileItStaysPublic()
    {
        AddReview(publicOfA, UserB, 4, "Worth a visit");

        var result = await places.UpdateAsync(Edit(publicOfA, isPublic: true), UserA);

        Assert.That(result, Is.EqualTo(StudyPlaceChangeResult.Success));
    }

    [Test]
    public async Task APlace_CanBeHiddenAndDeletedOnceItsReviewIsGone()
    {
        var id = AddReview(publicOfA, UserB, 4, "Worth a visit");
        await service.DeleteAsync(id, UserB);

        var confirmation = await places.GetForDeleteAsync(publicOfA, UserA);
        var hidden = await places.UpdateAsync(Edit(publicOfA, isPublic: false), UserA);
        var deleted = await places.DeleteAsync(publicOfA, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(confirmation!.HasReviews, Is.False);
            Assert.That(new[] { hidden, deleted }, Is.All.EqualTo(StudyPlaceChangeResult.Success));
        }
    }

    [Test]
    public async Task SessionsOfOthers_AreReportedBeforeReviews()
    {
        database.AddSession(publicOfA, new DateOnly(2026, 3, 1), ownerId: UserB);
        AddReview(publicOfA, UserB, 4, "Worth a visit");

        var hidden = await places.UpdateAsync(Edit(publicOfA, isPublic: false), UserA);
        var deleted = await places.DeleteAsync(publicOfA, UserA);

        Assert.That(new[] { hidden, deleted }, Is.All.EqualTo(StudyPlaceChangeResult.UsedByOthers));
    }

    private static ReviewFormViewModel Form(int rating = 4, string comment = "A good place.")
        => new() { Rating = rating, Comment = comment };

    private static StudyPlaceEditViewModel Edit(int id, bool isPublic)
        => new() { Id = id, Name = isPublic ? "Renamed" : "Hidden", Location = "Main Street 1", PlaceTypeId = 1, IsPublic = isPublic };

    private string AddUser(string id)
    {
        using var setup = database.CreateContext();
        setup.Users.Add(new ApplicationUser { Id = id, UserName = id });
        setup.SaveChanges();

        return id;
    }

    private int AddReview(int placeId, string userId, int rating, string comment, int minute = 0)
    {
        using var setup = database.CreateContext();
        var review = new Review
        {
            StudyPlaceId = placeId,
            UserId = userId,
            Rating = rating,
            Comment = comment,
            CreatedOnUtc = FirstMoment.AddMinutes(minute)
        };
        setup.Reviews.Add(review);
        setup.SaveChanges();

        return review.Id;
    }

    private async Task<List<Review>> StoredAsync() => await context.Reviews.AsNoTracking().ToListAsync();
}
