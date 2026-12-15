(function ($) {
    function trimmed(value) {
        return value.replace(/\r\n?/g, "\n").trim();
    }

    $.validator.addMethod("trimmedlength", function (value, element, params) {
        var length = trimmed(value).length;
        return length >= params.min && length <= params.max;
    });

    $.validator.unobtrusive.adapters.add("trimmedlength", ["min", "max"], function (options) {
        var element = options.element;
        options.rules.trimmedlength = { min: parseInt(options.params.min, 10), max: parseInt(options.params.max, 10) };
        options.messages.trimmedlength = function () {
            var messageName = trimmed(element.value).length === 0 ? "data-val-required" : "data-val-length";
            return element.getAttribute(messageName);
        };
    });

    // The default length rules count the surrounding whitespace, so this rule replaces them.
    $(function () {
        $("textarea[data-val-trimmedlength]").removeAttr("maxlength").rules("remove", "minlength maxlength rangelength");
    });
})(jQuery);
