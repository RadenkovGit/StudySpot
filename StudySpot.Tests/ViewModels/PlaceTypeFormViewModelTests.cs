using System.ComponentModel.DataAnnotations;
using StudySpot.ViewModels.Admin;

namespace StudySpot.Tests.ViewModels;

[TestFixture]
public class PlaceTypeFormViewModelTests
{
    [TestCase("L")]
    [TestCase("123456789012345678901234567890")]
    [TestCase("   123456789012345678901234567890   ")]
    public void Name_OfAnAllowedLength_IsValid(string name)
    {
        var model = new PlaceTypeFormViewModel { Name = name };

        Assert.That(Validate(model), Is.Empty);
    }

    [TestCase(null, "The Name field is required.")]
    [TestCase("", "The Name field is required.")]
    [TestCase("   \t ", "The Name field is required.")]
    [TestCase("1234567890123456789012345678901", "The name can be at most 30 characters.")]
    public void Name_ThatIsMissingOrTooLong_IsRejected(string? name, string message)
    {
        var model = new PlaceTypeFormViewModel { Name = name! };

        Assert.That(Validate(model), Is.EqualTo(new[] { message }));
    }

    [Test]
    public void Name_IsTrimmed()
        => Assert.That(new PlaceTypeFormViewModel { Name = "  Lab  " }.Name, Is.EqualTo("Lab"));

    private static IEnumerable<string?> Validate(PlaceTypeFormViewModel model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);

        return results.Select(r => r.ErrorMessage);
    }
}
