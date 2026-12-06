namespace NhatDucSoftware.Core.Helpers;

public static class HomeworkMonthlyAverage
{
    // Trung bình cộng đơn giản các bài đã chấm; bài chưa nộp/chưa chấm (null) không tính.
    public static decimal? Compute(IEnumerable<decimal?> scores)
    {
        var graded = scores.Where(s => s is not null).Select(s => s!.Value).ToList();
        if (graded.Count == 0)
        {
            return null;
        }

        return Math.Round(graded.Average(), 1, MidpointRounding.AwayFromZero);
    }
}
