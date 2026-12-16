using System.ComponentModel.DataAnnotations;
using StudySpot.ViewModels.StudyGoals;

namespace StudySpot.Tests.ViewModels;

[TestFixture]
[Category("Unit")]
public class StudyGoalViewModelTests
{
    [TestCase(0, 5, 5)]
    [TestCase(1, 0, 60)]
    [TestCase(12, 30, 750)]
    [TestCase(168, 0, 10080)]
    public void Target_WithinTheLimits_IsValid(int hours, int minutes, int total)
    {
        var model = new StudyGoalTargetViewModel { Hours = hours, Minutes = minutes };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Errors(model), Is.Empty);
            Assert.That(model.TargetMinutes, Is.EqualTo(total));
        }
    }

    [TestCase(0, 0)]
    [TestCase(0, 4)]
    [TestCase(168, 1)]
    public void Target_OutsideTheTotalLimits_IsRejected(int hours, int minutes)
    {
        var model = new StudyGoalTargetViewModel { Hours = hours, Minutes = minutes };

        Assert.That(Errors(model).Single().ErrorMessage, Is.EqualTo(StudyGoalTargetViewModel.TotalError));
    }

    [TestCase(-1, 10, nameof(StudyGoalTargetViewModel.Hours))]
    [TestCase(169, 0, nameof(StudyGoalTargetViewModel.Hours))]
    [TestCase(int.MaxValue, 0, nameof(StudyGoalTargetViewModel.Hours))]
    [TestCase(1, -1, nameof(StudyGoalTargetViewModel.Minutes))]
    [TestCase(1, 60, nameof(StudyGoalTargetViewModel.Minutes))]
    [TestCase(null, 10, nameof(StudyGoalTargetViewModel.Hours))]
    [TestCase(1, null, nameof(StudyGoalTargetViewModel.Minutes))]
    public void HoursAndMinutes_AreCheckedOnTheirOwn(int? hours, int? minutes, string member)
    {
        var model = new StudyGoalTargetViewModel { Hours = hours, Minutes = minutes };

        Assert.That(Errors(model).SelectMany(e => e.MemberNames), Is.EqualTo(new[] { member }));
    }

    [Test]
    public void Form_RequiresADate()
    {
        var model = new StudyGoalFormViewModel { Hours = 1, Minutes = 0 };

        Assert.That(Errors(model).SelectMany(e => e.MemberNames), Is.EqualTo(new[] { nameof(model.Date) }));
    }

    [TestCase(StudyGoalStatus.Current, true)]
    [TestCase(StudyGoalStatus.Upcoming, true)]
    [TestCase(StudyGoalStatus.Past, false)]
    public void OnlyCurrentAndUpcomingGoals_CanBeChanged(StudyGoalStatus status, bool expected)
    {
        Assert.That(new StudyGoalListItemViewModel { Status = status }.CanChange, Is.EqualTo(expected));
    }

    [Test]
    public void ListItem_ShowsTheWholeWeekAndTheTarget()
    {
        var goal = new StudyGoalListItemViewModel { WeekStartDate = new DateOnly(2026, 12, 28), TargetMinutes = 605 };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goal.WeekEndDate, Is.EqualTo(new DateOnly(2027, 1, 3)));
            Assert.That(goal.Target, Is.EqualTo("10 h 5 min"));
        }
    }

    [TestCase(600, 0, 0, 0, false, "10 h", "0 min")]
    [TestCase(600, 150, 25, 25, false, "7 h 30 min", "0 min")]
    // Rounded down: one minute short is not 100%.
    [TestCase(10080, 10079, 99, 99, false, "1 min", "0 min")]
    [TestCase(600, 600, 100, 100, true, "0 min", "0 min")]
    [TestCase(600, 601, 100, 100, true, "0 min", "1 min")]
    // The bar stops at 100%, the numbers do not.
    [TestCase(60, 1830, 3050, 100, true, "0 min", "29 h 30 min")]
    public void Progress_IsDescribedByMinutes(
        int target, long studied, long percentage, long bar, bool achieved, string remaining, string extra)
    {
        var goal = new StudyGoalListItemViewModel { TargetMinutes = target, StudiedMinutes = studied };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goal.Percentage, Is.EqualTo(percentage));
            Assert.That(goal.BarPercentage, Is.EqualTo(bar));
            Assert.That(goal.IsAchieved, Is.EqualTo(achieved));
            Assert.That(goal.Remaining, Is.EqualTo(remaining));
            Assert.That(goal.Extra, Is.EqualTo(extra));
        }
    }

    [Test]
    public void StudyTime_BeyondTheRangeOfInt_DoesNotOverflow()
    {
        var goal = new StudyGoalListItemViewModel { TargetMinutes = 60, StudiedMinutes = 6_000_000_000 };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goal.Percentage, Is.EqualTo(10_000_000_000));
            Assert.That(goal.Studied, Is.EqualTo("100000000 h"));
        }
    }

    private static List<ValidationResult> Errors(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);

        return results;
    }
}
