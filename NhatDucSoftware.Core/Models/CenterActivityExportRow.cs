namespace NhatDucSoftware.Core.Models;

public class CenterAttendanceExportRow
{
    public int ClassId { get; set; }
    public DateTime SessionDate { get; set; }
    public string ClassName { get; set; } = "";
    public int ShiftNumber { get; set; }
    public string StudentName { get; set; } = "";
    public string Status { get; set; } = "";
    public string TeacherName { get; set; } = "";
}

public class CenterTimesheetExportRow
{
    public int TeacherId { get; set; }
    public DateTime WorkDate { get; set; }
    public bool IsPreschoolShift { get; set; }
    public string TeacherName { get; set; } = "";
    public int ShiftNumber { get; set; }
    public bool IsPresent { get; set; }
    public string? Note { get; set; }
    public decimal ShiftPay { get; set; }
}
