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

    private static List<ValidationResult> Errors(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);

        return results;
    }
}
