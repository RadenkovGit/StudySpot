using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace StudySpot.ViewModels.StudySessions;

// The query string of the session history. Both dates are inclusive and either one can be left out.
public class StudySessionFilter
{
    private const string DateFormat = "yyyy-MM-dd";

    [FromQuery(Name = "placeId")]
    public int? PlaceId { get; set; }

    [FromQuery(Name = "from")]
    public DateOnly? From { get; set; }

    [FromQuery(Name = "to")]
    public DateOnly? To { get; set; }

    // Not bound by the framework, which would also accept numbers and combine several names. See ParseSort.
    [BindNever]
    public SessionSort Sort { get; set; }

    public bool HasFilters => PlaceId.HasValue || From.HasValue || To.HasValue;

    // Builds a filter from values that were carried through a link, ignoring everything that is not understood.
    public static StudySessionFilter Parse(string? placeId, string? from, string? to, string[]? sort)
    {
        return new StudySessionFilter
        {
            PlaceId = int.TryParse(placeId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null,
            From = ParseDate(from),
            To = ParseDate(to),
            Sort = ParseSort(sort)
        };
    }

    // Only a single value that is exactly the name of a sort counts.
    public static SessionSort ParseSort(string[]? values)
        => values is [var name] && Enum.GetNames<SessionSort>().Contains(name)
            ? Enum.Parse<SessionSort>(name)
            : SessionSort.NewestFirst;

    // The values that are not the defaults, as they appear in links.
    public Dictionary<string, string> ToRouteValues()
    {
        var values = new Dictionary<string, string>();

        if (PlaceId.HasValue)
        {
            values["placeId"] = PlaceId.Value.ToString(CultureInfo.InvariantCulture);
        }

        if (From.HasValue)
        {
            values["from"] = From.Value.ToString(DateFormat, CultureInfo.InvariantCulture);
        }

        if (To.HasValue)
        {
            values["to"] = To.Value.ToString(DateFormat, CultureInfo.InvariantCulture);
        }

        if (Sort != SessionSort.NewestFirst)
        {
            values["sort"] = Sort.ToString();
        }

        return values;
    }

    private static DateOnly? ParseDate(string? value)
        => DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
