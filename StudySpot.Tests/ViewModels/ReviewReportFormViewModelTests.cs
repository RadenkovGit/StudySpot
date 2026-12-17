using System.ComponentModel.DataAnnotations;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.ReviewReports;

namespace StudySpot.Tests.ViewModels;

[TestFixture]
public class ReviewReportFormViewModelTests
{
    [TestCaseSource(nameof(Reasons))]
    public void EveryReason_IsValidWithoutDetails(ReviewReportReason reason)
    {
        Assert.That(Errors(new ReviewReportFormViewModel { Reason = reason }), Is.Empty);
    }

    [TestCase(null)]
    [TestCase(0)]
    [TestCase(6)]
    [TestCase(-1)]
    public void AMissingOrUndefinedReason_IsRefused(int? reason)
    {
        var model = new ReviewReportFormViewModel { Reason = (ReviewReportReason?)reason };

        Assert.That(Errors(model), Is.EqualTo(new[] { "Please select a reason." }));
    }

    [TestCase(null, null)]
    [TestCase("", null)]
    [TestCase(" \r\n\t ", null)]
    [TestCase("  Rude. ", "Rude.")]
    [TestCase("\r\n one\r\ntwo \r\n", "one\ntwo")]
    public void Details_AreTrimmedAndBlankMeansNone(string? details, string? expected)
    {
        Assert.That(new ReviewReportFormViewModel { Details = details }.Details, Is.EqualTo(expected));
    }

    [TestCase(300, "", true)]
    [TestCase(300, "   ", true)]
    [TestCase(301, "", false)]
    public void Details_AreLimitedWithoutTheSurroundingWhitespace(int length, string padding, bool isValid)
    {
        var model = new ReviewReportFormViewModel
        {
            Reason = ReviewReportReason.Other,
            Details = padding + new string('a', length) + padding
        };

        Assert.That(
            Errors(model),
            isValid ? Is.Empty : Is.EqualTo(new[] { "The details can be at most 300 characters." }));
    }

    private static ReviewReportReason[] Reasons => Enum.GetValues<ReviewReportReason>();

    private static List<string?> Errors(ReviewReportFormViewModel model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);

        return results.Select(r => r.ErrorMessage).ToList();
    }
}
