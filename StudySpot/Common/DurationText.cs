namespace StudySpot.Common;

public static class DurationText
{
    public static string Format(long minutes)
    {
        var hours = minutes / 60;
        var rest = minutes % 60;

        return hours == 0 ? $"{rest} min" : rest == 0 ? $"{hours} h" : $"{hours} h {rest} min";
    }
}
