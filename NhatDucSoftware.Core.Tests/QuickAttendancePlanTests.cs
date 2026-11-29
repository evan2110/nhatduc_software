using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Core.Tests;

public class QuickAttendancePlanTests
{
    private static readonly List<(int StudentId, string FullName)> Students =
    [
        (1, "Nguyễn Văn An"),
        (2, "Trần Thị Mỹ"),
        (3, "Lê Đức An"),
        (4, "Phạm Minh Đức")
    ];

    private static readonly Dictionary<int, string> NoneSaved = new();

    [Fact]
    public void Build_MarksEveryonePresentByDefault()
    {
        var plan = QuickAttendancePlan.Build(Students, NoneSaved, null, null);

        Assert.Empty(plan.Errors);
        Assert.Equal(4, plan.PresentCount);
        Assert.All(plan.Records.Values, status => Assert.Equal("C", status));
    }

    [Fact]
    public void Build_MarksListedIdsAbsent()
    {
        var plan = QuickAttendancePlan.Build(Students, NoneSaved, [2], null);

        Assert.Equal("V", plan.Records[2]);
        Assert.Equal(3, plan.PresentCount);
        Assert.Equal(1, plan.AbsentCount);
    }

    [Fact]
    public void Build_MatchesNamesWithoutDiacritics()
    {
        var plan = QuickAttendancePlan.Build(Students, NoneSaved, null, ["tran thi my", "Duc"]);

        Assert.Empty(plan.Errors);
        Assert.Equal("V", plan.Records[2]);
        Assert.Equal("V", plan.Records[4]);
    }

    [Fact]
    public void Build_RejectsAmbiguousGivenName()
    {
        var plan = QuickAttendancePlan.Build(Students, NoneSaved, null, ["An"]);

        var error = Assert.Single(plan.Errors);
        Assert.Contains("Id 1", error);
        Assert.Contains("Id 3", error);
    }

    [Fact]
    public void Build_FullNameWinsOverGivenNameMatch()
    {
        var plan = QuickAttendancePlan.Build(Students, NoneSaved, null, ["Lê Đức An"]);

        Assert.Empty(plan.Errors);
        Assert.Equal("V", plan.Records[3]);
        Assert.Equal("C", plan.Records[1]);
    }

    [Fact]
    public void Build_RejectsUnknownStudents()
    {
        var plan = QuickAttendancePlan.Build(Students, NoneSaved, [99], ["Hoàng"]);

        Assert.Equal(2, plan.Errors.Count);
    }

    [Fact]
    public void Build_ReportsChangesAgainstSavedAttendance()
    {
        var saved = new Dictionary<int, string> { [1] = "V", [2] = "C", [3] = "" };

        var plan = QuickAttendancePlan.Build(Students, saved, null, null);

        var change = Assert.Single(plan.Changes);
        Assert.Equal(1, change.StudentId);
        Assert.Equal("V", change.From);
        Assert.Equal("C", change.To);
    }

    [Fact]
    public void Build_FlagsAllAbsent()
    {
        var plan = QuickAttendancePlan.Build(Students, NoneSaved, [1, 2, 3, 4], null);

        Assert.True(plan.AllAbsent);
    }

    [Fact]
    public void Build_ErrorsOnEmptyClass()
    {
        var plan = QuickAttendancePlan.Build([], NoneSaved, null, null);

        Assert.Single(plan.Errors);
    }
}

public class EntryDateTests
{
    private static readonly DateTime Today = new(2026, 11, 29);

    [Theory]
    [InlineData(null, "2026-11-29")]
    [InlineData("hôm nay", "2026-11-29")]
    [InlineData("Hôm qua", "2026-11-28")]
    [InlineData("yesterday", "2026-11-28")]
    [InlineData("hom kia", "2026-11-27")]
    [InlineData("2026-11-20", "2026-11-20")]
    [InlineData("05/11/2026", "2026-11-05")]
    [InlineData("5/11/2026", "2026-11-05")]
    public void Parse_AcceptsSupportedForms(string? input, string expected)
    {
        Assert.Equal(DateTime.Parse(expected), EntryDate.Parse(input, Today));
    }

    [Fact]
    public void Parse_RejectsGarbage()
    {
        Assert.Throws<InvalidOperationException>(() => EntryDate.Parse("tuần trước", Today));
    }

    [Fact]
    public void EnsureNotFuture_AllowsTodayAndPast()
    {
        EntryDate.EnsureNotFuture(Today, Today);
        EntryDate.EnsureNotFuture(Today.AddDays(-40), Today);
    }

    [Fact]
    public void EnsureNotFuture_RejectsTomorrow()
    {
        Assert.Throws<InvalidOperationException>(() => EntryDate.EnsureNotFuture(Today.AddDays(1), Today));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Trung tâm", "Center")]
    [InlineData("mam non", "Preschool")]
    [InlineData("Preschool", "Preschool")]
    public void NormalizeWorkPlace_MapsAliases(string? input, string? expected)
    {
        Assert.Equal(expected, MakeupEntryService.NormalizeWorkPlace(input));
    }

    [Fact]
    public void NormalizeWorkPlace_RejectsUnknown()
    {
        Assert.Throws<InvalidOperationException>(() => MakeupEntryService.NormalizeWorkPlace("nhà"));
    }
}
