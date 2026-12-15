using CardApplicationAPI.Models;
using System.Globalization;
using System.Linq.Expressions;

namespace CardApplicationAPI.Helpers
{
    public static class DateFilterHelper
    {
        private static readonly HashSet<string> AllowedPresets = new(StringComparer.OrdinalIgnoreCase)
        {
            "today", "yesterday", "last7days", "last30days",
            "thisMonth", "lastMonth", "thisQuarter", "thisYear", "custom"
        };

        private static readonly string[] IsoDateTimeFormats =
        [
            "yyyy-MM-dd'T'HH:mm:ss",
            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
            "yyyy-MM-dd'T'HH:mm",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-dd HH:mm:ss.FFFFFFF",
            "yyyy-MM-dd HH:mm"
        ];

        public static string? Resolve(
            DateFilterParams? input,
            string defaultDateField,
            IReadOnlySet<string> allowedDateFields,
            out ResolvedDateFilter? resolved,
            DateTime? utcNow = null)
        {
            resolved = null;
            if (input == null)
                return null;

            if (input.TzOffsetMinutes.HasValue && (input.TzOffsetMinutes.Value < -720 || input.TzOffsetMinutes.Value > 840))
                return "tzOffsetMinutes must be between -720 and 840.";

            var rawField = string.IsNullOrWhiteSpace(input.DateField) ? defaultDateField : input.DateField.Trim();
            if (!allowedDateFields.Contains(rawField))
                return $"Invalid dateField '{rawField}'. Allowed values: {string.Join(", ", allowedDateFields)}.";

            var normalizedField = rawField.ToLowerInvariant();
            var hasFrom = !string.IsNullOrWhiteSpace(input.FromDate);
            var hasTo = !string.IsNullOrWhiteSpace(input.ToDate);
            var preset = string.IsNullOrWhiteSpace(input.DatePreset) ? null : input.DatePreset.Trim().ToLowerInvariant();

            if (preset != null)
            {
                if (!AllowedPresets.Contains(preset))
                    return "Invalid datePreset. Allowed values: today, yesterday, last7days, last30days, thisMonth, lastMonth, thisQuarter, thisYear, custom.";

                if (preset != "custom")
                {
                    if (hasFrom || hasTo)
                        return "Cannot combine datePreset with fromDate or toDate. Use datePreset=custom or omit datePreset.";

                    var localToday = (utcNow ?? DateTime.UtcNow).AddMinutes(input.TzOffsetMinutes ?? 0).Date;
                    var (presetFrom, presetToExclusive) = ResolvePresetBounds(preset, localToday);
                    resolved = new ResolvedDateFilter(presetFrom, presetToExclusive, null, normalizedField);
                    return null;
                }
            }

            if (!hasFrom && !hasTo)
                return null;

            DateTime parsedFrom = default;
            if (hasFrom && !TryParseDate(input.FromDate!, out parsedFrom, out _))
                return "Invalid fromDate format. Use ISO date (yyyy-MM-dd) or ISO 8601 datetime.";

            DateTime parsedTo = default;
            var toIsDateOnly = false;
            if (hasTo && !TryParseDate(input.ToDate!, out parsedTo, out toIsDateOnly))
                return "Invalid toDate format. Use ISO date (yyyy-MM-dd) or ISO 8601 datetime.";

            if (hasFrom && hasTo)
            {
                var invalidOrder = toIsDateOnly
                    ? parsedFrom >= parsedTo.Date.AddDays(1)
                    : parsedFrom > parsedTo;
                if (invalidOrder)
                    return "fromDate cannot be later than toDate.";
            }

            resolved = new ResolvedDateFilter(
                hasFrom ? parsedFrom : null,
                hasTo && toIsDateOnly ? parsedTo.Date.AddDays(1) : null,
                hasTo && !toIsDateOnly ? parsedTo : null,
                normalizedField);

            return null;
        }

        public static IQueryable<T> ApplyDateFilter<T>(
            this IQueryable<T> query,
            ResolvedDateFilter? filter,
            Expression<Func<T, DateTime>> selector)
        {
            if (filter == null || !filter.HasRange)
                return query;

            return ApplyBounds(query, filter, selector.Body, selector.Parameters[0], typeof(DateTime));
        }

        public static IQueryable<T> ApplyNullableDateFilter<T>(
            this IQueryable<T> query,
            ResolvedDateFilter? filter,
            Expression<Func<T, DateTime?>> selector)
        {
            if (filter == null || !filter.HasRange)
                return query;

            return ApplyBounds(query, filter, selector.Body, selector.Parameters[0], typeof(DateTime?));
        }

        private static IQueryable<T> ApplyBounds<T>(
            IQueryable<T> query,
            ResolvedDateFilter filter,
            Expression body,
            ParameterExpression parameter,
            Type targetType)
        {
            if (filter.FromInclusive.HasValue)
            {
                var predicate = Expression.Lambda<Func<T, bool>>(
                    Expression.GreaterThanOrEqual(body, CreateParameterExpression(filter.FromInclusive.Value, targetType)),
                    parameter);
                query = query.Where(predicate);
            }

            if (filter.ToExclusive.HasValue)
            {
                var predicate = Expression.Lambda<Func<T, bool>>(
                    Expression.LessThan(body, CreateParameterExpression(filter.ToExclusive.Value, targetType)),
                    parameter);
                query = query.Where(predicate);
            }
            else if (filter.ToInclusive.HasValue)
            {
                var predicate = Expression.Lambda<Func<T, bool>>(
                    Expression.LessThanOrEqual(body, CreateParameterExpression(filter.ToInclusive.Value, targetType)),
                    parameter);
                query = query.Where(predicate);
            }

            return query;
        }

        private static Expression CreateParameterExpression(DateTime value, Type targetType)
        {
            var holder = new DateParameterHolder(value);
            Expression expr = Expression.Property(Expression.Constant(holder), nameof(DateParameterHolder.Value));
            return targetType == typeof(DateTime?) ? Expression.Convert(expr, typeof(DateTime?)) : expr;
        }

        private static (DateTime From, DateTime ToExclusive) ResolvePresetBounds(string preset, DateTime localToday)
        {
            return preset switch
            {
                "today" => (localToday, localToday.AddDays(1)),
                "yesterday" => (localToday.AddDays(-1), localToday),
                "last7days" => (localToday.AddDays(-6), localToday.AddDays(1)),
                "last30days" => (localToday.AddDays(-29), localToday.AddDays(1)),
                "thismonth" => (new DateTime(localToday.Year, localToday.Month, 1), new DateTime(localToday.Year, localToday.Month, 1).AddMonths(1)),
                "lastmonth" => (new DateTime(localToday.Year, localToday.Month, 1).AddMonths(-1), new DateTime(localToday.Year, localToday.Month, 1)),
                "thisquarter" => ResolveQuarterBounds(localToday),
                "thisyear" => (new DateTime(localToday.Year, 1, 1), new DateTime(localToday.Year + 1, 1, 1)),
                _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unsupported date preset.")
            };
        }

        private static (DateTime From, DateTime ToExclusive) ResolveQuarterBounds(DateTime localToday)
        {
            var quarterStartMonth = ((localToday.Month - 1) / 3) * 3 + 1;
            var start = new DateTime(localToday.Year, quarterStartMonth, 1);
            return (start, start.AddMonths(3));
        }

        private static bool TryParseDate(string raw, out DateTime value, out bool isDateOnly)
        {
            var trimmed = raw.Trim();
            if (DateTime.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateOnly))
            {
                value = DateTime.SpecifyKind(dateOnly, DateTimeKind.Unspecified);
                isDateOnly = true;
                return true;
            }

            if (HasTimezoneIndicator(trimmed) &&
                DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
            {
                value = dto.UtcDateTime;
                isDateOnly = false;
                return true;
            }

            if (DateTime.TryParseExact(trimmed, IsoDateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                value = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
                isDateOnly = false;
                return true;
            }

            value = default;
            isDateOnly = false;
            return false;
        }

        private static bool HasTimezoneIndicator(string value)
        {
            if (value.EndsWith('Z') || value.EndsWith('z'))
                return true;

            var timeSeparator = value.IndexOfAny(['T', 't', ' ']);
            if (timeSeparator < 0 || timeSeparator >= value.Length - 1)
                return false;

            var timePart = value[(timeSeparator + 1)..];
            return timePart.Contains('+') || timePart.Contains('-');
        }

        private sealed class DateParameterHolder(DateTime value)
        {
            public DateTime Value { get; } = value;
        }
    }
}
