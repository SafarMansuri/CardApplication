namespace CardApplicationAPI.Models
{
    public class DateFilterParams
    {
        public string? FromDate { get; set; }
        public string? ToDate { get; set; }
        public string? DatePreset { get; set; }
        public string? DateField { get; set; }
        public int? TzOffsetMinutes { get; set; }
    }

    public sealed record ResolvedDateFilter(
        DateTime? FromInclusive,
        DateTime? ToExclusive,
        DateTime? ToInclusive,
        string DateField)
    {
        public bool HasRange => FromInclusive.HasValue || ToExclusive.HasValue || ToInclusive.HasValue;
    }
}
