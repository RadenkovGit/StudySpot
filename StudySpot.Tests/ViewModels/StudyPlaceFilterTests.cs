using StudySpot.ViewModels.StudyPlaces;

namespace StudySpot.Tests.ViewModels;

[TestFixture]
[Category("Unit")]
public class StudyPlaceFilterTests
{
    [Test]
    public void ANewFilter_HasNoFilters_AndTheDefaultOrder()
    {
        var filter = new StudyPlaceFilter();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(filter.HasFilters, Is.False);
            Assert.That(filter.Sort, Is.EqualTo(PlaceSort.NameAscending));
        }
    }

    [Test]
    public void EveryFilter_CountsAsAFilter_ButTheOrderDoesNot()
    {
        var filters = new[]
        {
            new StudyPlaceFilter { Search = "x" },
            new StudyPlaceFilter { PlaceTypeId = 1 },
            new StudyPlaceFilter { HasWifi = true },
            new StudyPlaceFilter { HasPowerOutlets = true },
            new StudyPlaceFilter { MinRating = 3 },
            new StudyPlaceFilter { MineOnly = true },
            new StudyPlaceFilter { FavoritesOnly = true }
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(filters.Select(f => f.HasFilters), Is.All.True);
            Assert.That(new StudyPlaceFilter { Sort = PlaceSort.MostReviewed }.HasFilters, Is.False);
            Assert.That(new StudyPlaceFilter { Search = "   " }.HasFilters, Is.False);
        }
    }

    [TestCase(3.0)]
    [TestCase(4.0)]
    [TestCase(4.5)]
    public void Normalize_KeepsTheOfferedRatings(double rating)
    {
        var filter = new StudyPlaceFilter { MinRating = rating };

        filter.Normalize(isAuthenticated: true);

        Assert.That(filter.MinRating, Is.EqualTo(rating));
    }

    [TestCase(0.0)]
    [TestCase(2.0)]
    [TestCase(3.5)]
    [TestCase(5.0)]
    [TestCase(-4.0)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    public void Normalize_DropsARatingThatIsNotOffered(double rating)
    {
        var filter = new StudyPlaceFilter { MinRating = rating };

        filter.Normalize(isAuthenticated: true);

        Assert.That(filter.MinRating, Is.Null);
    }

    [TestCase((PlaceSort)(-1))]
    [TestCase((PlaceSort)4)]
    [TestCase((PlaceSort)99)]
    public void Normalize_ReplacesAnUnknownOrderWithTheDefault(PlaceSort sort)
    {
        var filter = new StudyPlaceFilter { Sort = sort };

        filter.Normalize(isAuthenticated: true);

        Assert.That(filter.Sort, Is.EqualTo(PlaceSort.NameAscending));
    }

    [Test]
    public void Normalize_KeepsAKnownOrder()
    {
        var filter = new StudyPlaceFilter { Sort = PlaceSort.HighestRated };

        filter.Normalize(isAuthenticated: false);

        Assert.That(filter.Sort, Is.EqualTo(PlaceSort.HighestRated));
    }

    [Test]
    public void Normalize_ForAnAnonymousVisitor_RemovesMyPlacesAndFavorites()
    {
        var filter = new StudyPlaceFilter { MineOnly = true, FavoritesOnly = true, HasWifi = true };

        filter.Normalize(isAuthenticated: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(filter.MineOnly, Is.False);
            Assert.That(filter.FavoritesOnly, Is.False);
            Assert.That(filter.HasWifi, Is.True);
        }
    }

    [Test]
    public void Normalize_ForASignedInUser_KeepsMyPlacesAndFavorites()
    {
        var filter = new StudyPlaceFilter { MineOnly = true, FavoritesOnly = true };

        filter.Normalize(isAuthenticated: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(filter.MineOnly, Is.True);
            Assert.That(filter.FavoritesOnly, Is.True);
        }
    }

    [TestCase("  quiet  ", "quiet")]
    [TestCase("   ", null)]
    [TestCase("", null)]
    [TestCase(null, null)]
    public void Normalize_TrimsTheSearch(string? search, string? expected)
    {
        var filter = new StudyPlaceFilter { Search = search };

        filter.Normalize(isAuthenticated: true);

        Assert.That(filter.Search, Is.EqualTo(expected));
    }
}
