(function ($) {
    // The hours and the minutes are checked together. Each one on its own is checked by the other rules.
    $.validator.addMethod("goaltotal", function (value, element, params) {
        var minutes = element.form.elements.Minutes.value;

        if (value === "" || minutes === "" || Number(value) < 0 || Number(minutes) < 0 || Number(minutes) > 59) {
            return true;
        }

        var total = Number(value) * 60 + Number(minutes);
        return total >= params.min && total <= params.max;
    });

    $.validator.unobtrusive.adapters.add("goaltotal", ["min", "max"], function (options) {
        options.rules.goaltotal = { min: Number(options.params.min), max: Number(options.params.max) };
        options.messages.goaltotal = options.message;
    });

    // Shows the Monday and the Sunday of the chosen week.
    function describeWeek(value) {
        var date = new Date(value + "T00:00:00Z");

        if (isNaN(date.getTime())) {
            return "";
        }

        date.setUTCDate(date.getUTCDate() - (date.getUTCDay() + 6) % 7);
        var monday = date.toISOString().slice(0, 10);
        date.setUTCDate(date.getUTCDate() + 6);

        return date.getUTCFullYear() > 9999 ? "" : "Week: " + monday + " to " + date.toISOString().slice(0, 10);
    }

    $(function () {
        $("#Minutes").on("input", function () {
            var hours = $("#Hours");

            if (hours.val() !== "") {
                hours.valid();
            }
        });

        $("#Date").on("input change", function () {
            $("#weekRange").text(describeWeek(this.value));
        });
    });
})(jQuery);
