namespace UniWay.Domain.Common;

/// <summary>
/// Canonical academic level values stored in FacultyStudents.StudentAcademic.
/// Represents the student's current academic level (1 to 4), distinct from the calendar
/// AcademicYear stored in StudentAcademicHistory.AcademicYear (e.g., "2026/2027").
/// </summary>
public static class StudentAcademicLevels
{
    public const int MinLevel = 1;
    public const int MaxLevel = 4;

    public static IReadOnlyList<int> AllowedValues { get; } = [1, 2, 3, 4];

    public static bool IsValid(int level) => level is >= MinLevel and <= MaxLevel;

    public static bool IsValid(string? rawValue) => TryParse(rawValue, out _);

    public static bool TryParse(string? rawValue, out int level)
    {
        level = 0;

        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return false;
        }

        var trimmed = rawValue.Trim();
        if (trimmed.Length != 1 || !int.TryParse(trimmed, out var parsed) || !IsValid(parsed))
        {
            return false;
        }

        level = parsed;
        return true;
    }

    public static int? ParseOrNull(string? rawValue)
        => TryParse(rawValue, out var level) ? level : null;
}
