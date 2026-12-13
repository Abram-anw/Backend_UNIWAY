using UniWay.Domain.Common;
using Xunit;

namespace UniWay.Tests;

public sealed class StudentAcademicLevelsTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void IsValid_Int_AcceptsOnlyLevelsOneThroughFour(int level)
    {
        Assert.True(StudentAcademicLevels.IsValid(level));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(5)]
    [InlineData(2026)]
    public void IsValid_Int_RejectsOutOfRangeValues(int level)
    {
        Assert.False(StudentAcademicLevels.IsValid(level));
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("2", 2)]
    [InlineData("3", 3)]
    [InlineData("4", 4)]
    [InlineData(" 3 ", 3)]
    public void TryParse_String_AcceptsValidLevelsOneThroughFour(string input, int expected)
    {
        Assert.True(StudentAcademicLevels.IsValid(input));
        Assert.True(StudentAcademicLevels.TryParse(input, out var parsed));
        Assert.Equal(expected, parsed);
        Assert.Equal(expected, StudentAcademicLevels.ParseOrNull(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("5")]
    [InlineData("03")]
    [InlineData("+3")]
    [InlineData("Level 3")]
    [InlineData("Third Year")]
    [InlineData("2026/2027")]
    public void TryParse_String_RejectsInvalidOrTextValues(string? input)
    {
        Assert.False(StudentAcademicLevels.IsValid(input));
        Assert.False(StudentAcademicLevels.TryParse(input, out _));
        Assert.Null(StudentAcademicLevels.ParseOrNull(input));
    }
}
