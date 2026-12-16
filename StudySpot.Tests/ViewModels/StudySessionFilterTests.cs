using StudySpot.ViewModels.StudySessions;

namespace StudySpot.Tests.ViewModels;

[TestFixture]
[Category("Unit")]
public class StudySessionFilterTests
{
    [Test]
    public void NewFilter_HasTheDefaults()
    {
        var filter = new StudySessionFilter();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(filter.Sort, Is.EqualTo(SessionSort.NewestFirst));
            Assert.That(filter.HasFilters, Is.False);
            Assert.That(filter.ToRouteValues(), Is.Empty);
        }
    }

    [Test]
    public void Sort_IsNotAFilter()
    {
        Assert.That(new StudySessionFilter { Sort = SessionSort.LongestDuration }.HasFilters, Is.False);
    }

    [Test]
    public void ToRouteValues_HoldsOnlyWhatIsNotDefault()
    {
        var filter = new StudySessionFilter
        {
            PlaceId = 4,
            From = new DateOnly(2026, 3, 1),
            To = new DateOnly(2026, 3, 9),
            Sort = SessionSort.ShortestDuration
        };

        Assert.That(
            filter.ToRouteValues(),
            Is.EqualTo(new Dictionary<string, string>
            {
                ["placeId"] = "4",
                ["from"] = "2026-03-01",
                ["to"] = "2026-03-09",
                ["sort"] = "ShortestDuration"
            }));
    }

    [Test]
    public void Parse_ReadsTheValuesThatWereCarriedInALink()
    {
        var filter = StudySessionFilter.Parse("7", "2026-03-01", "2026-03-09", new[] { "OldestFirst" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(filter.PlaceId, Is.EqualTo(7));
            Assert.That(filter.From, Is.EqualTo(new DateOnly(2026, 3, 1)));
            Assert.That(filter.To, Is.EqualTo(new DateOnly(2026, 3, 9)));
            Assert.That(filter.Sort, Is.EqualTo(SessionSort.OldestFirst));
        }
    }

    [TestCase("//evil.example", "https://evil.example", "03/01/2026", "7")]
    [TestCase("-5", "2026-02-30", "x", "oldestfirst")]
    [TestCase("1e3", "20260301", " ", "NewestFirst,OldestFirst")]
    [TestCase(null, null, null, null)]
    public void Parse_IgnoresEverythingElse(string? placeId, string? from, string? to, string? sort)
    {
        var filter = StudySessionFilter.Parse(placeId, from, to, sort == null ? null : new[] { sort });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(filter.PlaceId, Is.Null);
            Assert.That(filter.From, Is.Null);
            Assert.That(filter.To, Is.Null);
            Assert.That(filter.Sort, Is.EqualTo(SessionSort.NewestFirst));
        }
    }

    [TestCase("NewestFirst", SessionSort.NewestFirst)]
    [TestCase("OldestFirst", SessionSort.OldestFirst)]
    [TestCase("LongestDuration", SessionSort.LongestDuration)]
    [TestCase("ShortestDuration", SessionSort.ShortestDuration)]
    public void ParseSort_AcceptsEveryName(string name, SessionSort expected)
    {
        Assert.That(StudySessionFilter.ParseSort(new[] { name }), Is.EqualTo(expected));
    }

    [TestCase("")]
    [TestCase("1")]
    [TestCase("OldestFirst,LongestDuration")]
    [TestCase("OldestFirst", "LongestDuration")]
    [TestCase("OldestFirst", "OldestFirst")]
    public void ParseSort_RejectsNumbersCombinationsAndRepetitions(params string[] values)
    {
        Assert.That(StudySessionFilter.ParseSort(values), Is.EqualTo(SessionSort.NewestFirst));
    }

    [TestCase(0, "0 min")]
    [TestCase(5, "5 min")]
    [TestCase(59, "59 min")]
    [TestCase(60, "1 h")]
    [TestCase(125, "2 h 5 min")]
    [TestCase(600, "10 h")]
    [TestCase(1505, "25 h 5 min")]
    public void FormatDuration_ShowsHoursAndMinutes(long minutes, string expected)
    {
        Assert.That(StudySessionHistoryViewModel.FormatDuration(minutes), Is.EqualTo(expected));
    }
}
