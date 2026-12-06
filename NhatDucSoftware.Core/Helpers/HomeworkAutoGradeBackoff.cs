namespace NhatDucSoftware.Core.Helpers;

// How long the background grader waits before trying one submission or one Zalo slip again.
// It never gives up: the wait doubles from 2 minutes and stays at 1 hour once it gets there.
public static class HomeworkAutoGradeBackoff
{
    public static readonly TimeSpan First = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan Max = TimeSpan.FromHours(1);

    public static TimeSpan Delay(int failures)
    {
        if (failures <= 1)
        {
            return First;
        }

        var minutes = First.TotalMinutes * Math.Pow(2, Math.Min(failures - 1, 10));
        return minutes >= Max.TotalMinutes ? Max : TimeSpan.FromMinutes(minutes);
    }
}
