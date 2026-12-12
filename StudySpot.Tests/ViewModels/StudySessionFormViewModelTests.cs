using System.ComponentModel.DataAnnotations;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.Tests.ViewModels;

[TestFixture]
[Category("Unit")]
public class StudySessionFormViewModelTests
{
    [Test]
    public void Validation_WithoutRequiredValues_ReportsEachOfThem()
    {
        var members = InvalidMembers(new StudySessionFormViewModel());

        Assert.That(members, Is.EquivalentTo(new[] { "StudyPlaceId", "Date", "DurationMinutes" }));
    }

    [TestCase(SessionMinDurationMinutes, true)]
    [TestCase(SessionMaxDurationMinutes, true)]
    [TestCase(SessionMinDurationMinutes - 1, false)]
    [TestCase(SessionMaxDurationMinutes + 1, false)]
    [TestCase(-1, false)]
    public void Validation_ChecksTheDurationLimits(int minutes, bool isValid)
    {
        var model = ValidModel();
        model.DurationMinutes = minutes;

        Assert.That(InvalidMembers(model), isValid ? Is.Empty : Is.EqualTo(new[] { "DurationMinutes" }));
    }

    [TestCase(SessionNotesMaxLength, true)]
    [TestCase(SessionNotesMaxLength + 1, false)]
    public void Validation_ChecksTheNotesLength(int length, bool isValid)
    {
        var model = ValidModel();
        model.Notes = new string('a', length);

        Assert.That(InvalidMembers(model), isValid ? Is.Empty : Is.EqualTo(new[] { "Notes" }));
    }

    [TestCase("  Chapter 4  ", "Chapter 4")]
    [TestCase("   ", null)]
    [TestCase(null, null)]
    public void Notes_AreTrimmedAndBlankTextIsDropped(string? input, string? expected)
    {
        var model = new StudySessionFormViewModel { Notes = input };

        Assert.That(model.Notes, Is.EqualTo(expected));
    }

    private static StudySessionFormViewModel ValidModel() => new()
    {
        StudyPlaceId = 1,
        Date = new DateOnly(2026, 3, 10),
        DurationMinutes = 60
    };

    private static IEnumerable<string> InvalidMembers(StudySessionFormViewModel model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);

        return results.SelectMany(r => r.MemberNames);
    }
}
