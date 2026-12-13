using System.IO;
using ClosedXML.Excel;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;

namespace NhatDucSoftware.Core.Services;

public class ExcelExportService
{
    public void ExportRevenueByMonthToExcel(int year, List<RevenueByMonthStat> data, string filePath)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add($"Doanh thu {year}");

        worksheet.Cell(1, 1).Value = "Thống kê doanh thu theo tháng";
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Range(1, 1, 1, 2).Merge();

        worksheet.Cell(2, 1).Value = $"Năm: {year}";
        worksheet.Cell(2, 1).Style.Font.Bold = true;

        worksheet.Cell(4, 1).Value = "Tháng";
        worksheet.Cell(4, 2).Value = "Doanh thu";
        worksheet.Range(4, 1, 4, 2).Style.Font.Bold = true;
        worksheet.Range(4, 1, 4, 2).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 5;
        decimal totalRevenue = 0;
        foreach (var item in data)
        {
            worksheet.Cell(row, 1).Value = item.MonthName;
            worksheet.Cell(row, 2).Value = item.TotalRevenue;
            worksheet.Cell(row, 2).Style.NumberFormat.Format = "#,##0";
            totalRevenue += item.TotalRevenue;
            row++;
        }

        worksheet.Cell(row, 1).Value = "Tổng cộng";
        worksheet.Cell(row, 1).Style.Font.Bold = true;
        worksheet.Cell(row, 2).Value = totalRevenue;
        worksheet.Cell(row, 2).Style.Font.Bold = true;
        worksheet.Cell(row, 2).Style.NumberFormat.Format = "#,##0";
        worksheet.Range(row, 1, row, 2).Style.Fill.BackgroundColor = XLColor.LightYellow;

        worksheet.Column(1).Width = 20;
        worksheet.Column(2).Width = 20;

        workbook.SaveAs(filePath);
    }

    public void ExportRevenueByYearToExcel(List<RevenueByYearStat> data, string filePath)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Doanh thu theo năm");

        worksheet.Cell(1, 1).Value = "Thống kê doanh thu theo năm";
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Range(1, 1, 1, 2).Merge();

        worksheet.Cell(3, 1).Value = "Năm";
        worksheet.Cell(3, 2).Value = "Doanh thu";
        worksheet.Range(3, 1, 3, 2).Style.Font.Bold = true;
        worksheet.Range(3, 1, 3, 2).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 4;
        decimal totalRevenue = 0;
        foreach (var item in data.OrderBy(x => x.Year))
        {
            worksheet.Cell(row, 1).Value = item.Year;
            worksheet.Cell(row, 2).Value = item.TotalRevenue;
            worksheet.Cell(row, 2).Style.NumberFormat.Format = "#,##0";
            totalRevenue += item.TotalRevenue;
            row++;
        }

        worksheet.Cell(row, 1).Value = "Tổng cộng";
        worksheet.Cell(row, 1).Style.Font.Bold = true;
        worksheet.Cell(row, 2).Value = totalRevenue;
        worksheet.Cell(row, 2).Style.Font.Bold = true;
        worksheet.Cell(row, 2).Style.NumberFormat.Format = "#,##0";
        worksheet.Range(row, 1, row, 2).Style.Fill.BackgroundColor = XLColor.LightYellow;

        worksheet.Column(1).Width = 20;
        worksheet.Column(2).Width = 20;

        workbook.SaveAs(filePath);
    }

    public void ExportExpenseByMonthToExcel(int year, List<MonthlyAmountStat> monthly, List<TeacherExpenseDetailStat> details, string filePath)
    {
        using var workbook = new XLWorkbook();
        var monthlySheet = workbook.Worksheets.Add($"Chi tháng {year}");
        WriteMonthlyAmountSheet(monthlySheet, $"Tổng chi lương giáo viên (sau điều chỉnh) năm {year}", "Tổng chi", monthly);

        var detailSheet = workbook.Worksheets.Add("Chi tiết giáo viên");
        detailSheet.Cell(1, 1).Value = $"Chi tiết chi lương giáo viên năm {year}";
        detailSheet.Cell(1, 1).Style.Font.Bold = true;
        detailSheet.Range(1, 1, 1, 3).Merge();
        detailSheet.Cell(3, 1).Value = "TT";
        detailSheet.Cell(3, 2).Value = "Giáo viên";
        detailSheet.Cell(3, 3).Value = "Tổng chi";
        detailSheet.Range(3, 1, 3, 3).Style.Font.Bold = true;
        detailSheet.Range(3, 1, 3, 3).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 4;
        var index = 1;
        foreach (var item in details)
        {
            detailSheet.Cell(row, 1).Value = index++;
            detailSheet.Cell(row, 2).Value = item.TeacherName;
            detailSheet.Cell(row, 3).Value = item.TotalAmount;
            detailSheet.Cell(row, 3).Style.NumberFormat.Format = "#,##0";
            row++;
        }

        detailSheet.Column(1).Width = 8;
        detailSheet.Column(2).Width = 30;
        detailSheet.Column(3).Width = 18;
        workbook.SaveAs(filePath);
    }

    public void ExportTuitionEarnedByMonthToExcel(int year, List<MonthlyAmountStat> monthly, List<ClassTuitionDetailStat> details, string filePath)
    {
        using var workbook = new XLWorkbook();
        var monthlySheet = workbook.Worksheets.Add($"Thu tháng {year}");
        WriteMonthlyAmountSheet(monthlySheet, $"Tổng thu học phí điểm danh (sau giảm) năm {year}", "Tổng thu", monthly);

        var detailSheet = workbook.Worksheets.Add("Chi tiết lớp");
        detailSheet.Cell(1, 1).Value = $"Chi tiết thu học phí theo lớp năm {year}";
        detailSheet.Cell(1, 1).Style.Font.Bold = true;
        detailSheet.Range(1, 1, 1, 3).Merge();
        detailSheet.Cell(3, 1).Value = "TT";
        detailSheet.Cell(3, 2).Value = "Lớp";
        detailSheet.Cell(3, 3).Value = "Tổng thu";
        detailSheet.Range(3, 1, 3, 3).Style.Font.Bold = true;
        detailSheet.Range(3, 1, 3, 3).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 4;
        var index = 1;
        foreach (var item in details)
        {
            detailSheet.Cell(row, 1).Value = index++;
            detailSheet.Cell(row, 2).Value = item.ClassName;
            detailSheet.Cell(row, 3).Value = item.TotalAmount;
            detailSheet.Cell(row, 3).Style.NumberFormat.Format = "#,##0";
            row++;
        }

        detailSheet.Column(1).Width = 8;
        detailSheet.Column(2).Width = 30;
        detailSheet.Column(3).Width = 18;
        workbook.SaveAs(filePath);
    }

    public void ExportEnrollmentByMonthToExcel(int year, List<MonthlyEnrollmentStat> data, string filePath)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add($"HocVienLop {year}");

        worksheet.Cell(1, 1).Value = "Thống kê học viên và lớp theo tháng";
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Range(1, 1, 1, 3).Merge();
        worksheet.Cell(2, 1).Value = $"Năm: {year}";
        worksheet.Cell(2, 1).Style.Font.Bold = true;

        worksheet.Cell(4, 1).Value = "Tháng";
        worksheet.Cell(4, 2).Value = "Tổng học viên";
        worksheet.Cell(4, 3).Value = "Tổng lớp hoạt động";
        worksheet.Range(4, 1, 4, 3).Style.Font.Bold = true;
        worksheet.Range(4, 1, 4, 3).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 5;
        foreach (var item in data.OrderBy(x => x.Month))
        {
            worksheet.Cell(row, 1).Value = item.MonthName;
            worksheet.Cell(row, 2).Value = item.StudentCount;
            worksheet.Cell(row, 3).Value = item.ClassCount;
            row++;
        }

        worksheet.Column(1).Width = 20;
        worksheet.Column(2).Width = 18;
        worksheet.Column(3).Width = 22;
        workbook.SaveAs(filePath);
    }

    private static void WriteMonthlyAmountSheet(IXLWorksheet worksheet, string title, string amountHeader, List<MonthlyAmountStat> data)
    {
        worksheet.Cell(1, 1).Value = title;
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Range(1, 1, 1, 2).Merge();

        worksheet.Cell(3, 1).Value = "Tháng";
        worksheet.Cell(3, 2).Value = amountHeader;
        worksheet.Range(3, 1, 3, 2).Style.Font.Bold = true;
        worksheet.Range(3, 1, 3, 2).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 4;
        decimal total = 0;
        foreach (var item in data.OrderBy(x => x.Month))
        {
            worksheet.Cell(row, 1).Value = item.MonthName;
            worksheet.Cell(row, 2).Value = item.Amount;
            worksheet.Cell(row, 2).Style.NumberFormat.Format = "#,##0";
            total += item.Amount;
            row++;
        }

        worksheet.Cell(row, 1).Value = "Tổng cộng";
        worksheet.Cell(row, 1).Style.Font.Bold = true;
        worksheet.Cell(row, 2).Value = total;
        worksheet.Cell(row, 2).Style.Font.Bold = true;
        worksheet.Cell(row, 2).Style.NumberFormat.Format = "#,##0";
        worksheet.Range(row, 1, row, 2).Style.Fill.BackgroundColor = XLColor.LightYellow;

        worksheet.Column(1).Width = 20;
        worksheet.Column(2).Width = 20;
    }

    public void ExportStudentEvaluationsByMonthToExcel(string studentName, int year, int month, List<StudentEvaluationRow> data, string filePath, List<HomeworkMonthlyScore>? homework = null)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add($"DanhGia_{month:D2}_{year}");

        worksheet.Cell(1, 1).Value = "Bảng điểm / nhận xét theo tháng";
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Range(1, 1, 1, 5).Merge();

        worksheet.Cell(2, 1).Value = $"Học viên: {studentName}";
        worksheet.Cell(3, 1).Value = $"Tháng/Năm: {month:D2}/{year}";
        worksheet.Cell(2, 1).Style.Font.Bold = true;
        worksheet.Cell(3, 1).Style.Font.Bold = true;

        worksheet.Cell(5, 1).Value = "Lớp";
        worksheet.Cell(5, 2).Value = "Giáo viên";
        worksheet.Cell(5, 3).Value = "Điểm";
        worksheet.Cell(5, 4).Value = "Nhận xét";
        worksheet.Cell(5, 5).Value = "Ngày";
        worksheet.Range(5, 1, 5, 5).Style.Font.Bold = true;
        worksheet.Range(5, 1, 5, 5).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 6;
        foreach (var item in data)
        {
            worksheet.Cell(row, 1).Value = item.Lop;
            worksheet.Cell(row, 2).Value = item.GiaoVien;
            worksheet.Cell(row, 3).Value = item.Diem;
            worksheet.Cell(row, 4).Value = item.NhanXet;
            worksheet.Cell(row, 5).Value = item.Ngay;
            row++;
        }

        if (homework is { Count: > 0 })
        {
            row += 2;
            worksheet.Cell(row, 1).Value = "Chi tiết điểm bài tập trong tháng";
            worksheet.Cell(row, 1).Style.Font.Bold = true;
            worksheet.Cell(row, 1).Style.Font.FontSize = 12;
            row++;

            worksheet.Cell(row, 1).Value = "Lớp";
            worksheet.Cell(row, 2).Value = "Ngày giao";
            worksheet.Cell(row, 3).Value = "Điểm";
            worksheet.Cell(row, 4).Value = "Tên bài";
            worksheet.Range(row, 1, row, 4).Style.Font.Bold = true;
            worksheet.Range(row, 1, row, 4).Style.Fill.BackgroundColor = XLColor.LightGray;
            row++;

            foreach (var group in homework.GroupBy(h => h.ClassId))
            {
                foreach (var hw in group)
                {
                    worksheet.Cell(row, 1).Value = hw.ClassName;
                    worksheet.Cell(row, 2).Value = hw.AssignedOn == default ? "" : hw.AssignedOn.ToString("dd/MM/yyyy");
                    if (hw.Score is decimal score)
                    {
                        worksheet.Cell(row, 3).Value = score;
                    }
                    else
                    {
                        worksheet.Cell(row, 3).Value = "Chưa nộp";
                        worksheet.Cell(row, 3).Style.Font.FontColor = XLColor.Gray;
                    }

                    worksheet.Cell(row, 4).Value = hw.Title;
                    row++;
                }

                var average = HomeworkMonthlyAverage.Compute(group.Select(h => h.Score));
                worksheet.Cell(row, 1).Value = group.First().ClassName;
                worksheet.Cell(row, 2).Value = "Điểm TB";
                worksheet.Cell(row, 3).Value = average is decimal avg ? avg : "—";
                worksheet.Cell(row, 4).Value = $"{group.Count(h => h.Score is not null)}/{group.Count()} bài đã chấm";
                worksheet.Range(row, 1, row, 4).Style.Font.Bold = true;
                worksheet.Range(row, 1, row, 4).Style.Fill.BackgroundColor = XLColor.LightYellow;
                row++;
            }
        }

        worksheet.Column(1).Width = 24;
        worksheet.Column(2).Width = 24;
        worksheet.Column(3).Width = 10;
        worksheet.Column(4).Width = 50;
        worksheet.Column(5).Width = 14;

        workbook.SaveAs(filePath);
    }

    public void ExportStudentsToExcel(List<Student> data, string filePath)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("HocVien");

        worksheet.Cell(1, 1).Value = "Danh sách học viên";
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Range(1, 1, 1, 9).Merge();

        worksheet.Cell(3, 1).Value = "Mã học viên";
        worksheet.Cell(3, 2).Value = "Họ và tên";
        worksheet.Cell(3, 3).Value = "Lớp";
        worksheet.Cell(3, 4).Value = "Số điện thoại";
        worksheet.Cell(3, 5).Value = "Email";
        worksheet.Cell(3, 6).Value = "Năm sinh";
        worksheet.Cell(3, 7).Value = "Địa chỉ";
        worksheet.Cell(3, 8).Value = "Trạng thái";
        worksheet.Cell(3, 9).Value = "Số dư";
        worksheet.Range(3, 1, 3, 9).Style.Font.Bold = true;
        worksheet.Range(3, 1, 3, 9).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 4;
        foreach (var item in data)
        {
            worksheet.Cell(row, 1).Value = item.Id;
            worksheet.Cell(row, 2).Value = item.FullName;
            worksheet.Cell(row, 3).Value = item.ClassName;
            worksheet.Cell(row, 4).Value = item.Phone;
            worksheet.Cell(row, 5).Value = item.Email ?? string.Empty;
            worksheet.Cell(row, 6).Value = item.BirthYear?.ToString() ?? string.Empty;
            worksheet.Cell(row, 7).Value = item.Address ?? string.Empty;
            worksheet.Cell(row, 8).Value = item.Status;
            worksheet.Cell(row, 9).Value = item.Balance;
            row++;
        }

        worksheet.Column(1).Width = 12;
        worksheet.Column(2).Width = 24;
        worksheet.Column(3).Width = 22;
        worksheet.Column(4).Width = 18;
        worksheet.Column(5).Width = 24;
        worksheet.Column(6).Width = 12;
        worksheet.Column(7).Width = 28;
        worksheet.Column(8).Width = 14;

        workbook.SaveAs(filePath);
    }

    public void ExportPaymentListToExcel(List<PaymentClassListRow> data, int month, int year, string filePath)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("HocPhi");

        worksheet.Cell(1, 1).Value = "Danh sách học phí";
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Range(1, 1, 1, 8).Merge();

        worksheet.Cell(2, 1).Value = $"Tháng: {month:D2}/{year}";
        worksheet.Cell(2, 1).Style.Font.Bold = true;

        worksheet.Cell(4, 1).Value = "Thứ tự";
        worksheet.Cell(4, 2).Value = "Họ và tên";
        worksheet.Cell(4, 3).Value = "Lớp";
        worksheet.Cell(4, 4).Value = "Ngày thu";
        worksheet.Cell(4, 5).Value = "Số tiền cần đóng";
        worksheet.Cell(4, 6).Value = "Số tiền đã thu";
        worksheet.Cell(4, 7).Value = "Số tiền còn lại";
        worksheet.Cell(4, 8).Value = "Người thu";
        worksheet.Range(4, 1, 4, 8).Style.Font.Bold = true;
        worksheet.Range(4, 1, 4, 8).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 5;
        foreach (var item in data)
        {
            worksheet.Cell(row, 1).Value = item.ThuTu;
            worksheet.Cell(row, 2).Value = item.HoVaTen;
            worksheet.Cell(row, 3).Value = item.Lop;
            worksheet.Cell(row, 4).Value = item.NgayThu;
            worksheet.Cell(row, 5).Value = item.SoTienCanDong;
            worksheet.Cell(row, 6).Value = item.SoTien;
            worksheet.Cell(row, 7).Value = item.SoTienConLai;
            worksheet.Range(row, 5, row, 7).Style.NumberFormat.Format = "#,##0";
            if (item.SoTienConLai > 0)
            {
                worksheet.Cell(row, 7).Style.Font.FontColor = XLColor.Red;
            }
            worksheet.Cell(row, 8).Value = item.NguoiThu;
            row++;
        }

        if (data.Count > 0)
        {
            worksheet.Cell(row, 2).Value = "Tổng cộng";
            worksheet.Cell(row, 5).Value = data.Sum(x => x.SoTienCanDong);
            worksheet.Cell(row, 6).Value = data.Sum(x => x.SoTien);
            worksheet.Cell(row, 7).Value = data.Sum(x => x.SoTienConLai);
            worksheet.Range(row, 5, row, 7).Style.NumberFormat.Format = "#,##0";
            worksheet.Range(row, 1, row, 8).Style.Font.Bold = true;
            worksheet.Range(row, 1, row, 8).Style.Fill.BackgroundColor = XLColor.LightYellow;
        }

        worksheet.Column(1).Width = 10;
        worksheet.Column(2).Width = 28;
        worksheet.Column(3).Width = 18;
        worksheet.Column(4).Width = 20;
        worksheet.Column(5).Width = 18;
        worksheet.Column(6).Width = 18;
        worksheet.Column(7).Width = 18;
        worksheet.Column(8).Width = 18;

        workbook.SaveAs(filePath);
    }

    public void ExportTuitionByClassToExcel(List<ClassTuitionMonthDetail> classes, int month, int year, string filePath)
    {
        using var workbook = new XLWorkbook();
        var usedSheetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var summary = workbook.Worksheets.Add(GetUniqueSheetName("Tong hop", usedSheetNames));
        summary.Cell(1, 1).Value = "Học phí theo lớp";
        summary.Cell(1, 1).Style.Font.Bold = true;
        summary.Cell(1, 1).Style.Font.FontSize = 14;
        summary.Range(1, 1, 1, 8).Merge();
        summary.Cell(2, 1).Value = $"Tháng: {month:D2}/{year}";
        summary.Cell(2, 1).Style.Font.Bold = true;

        summary.Cell(4, 1).Value = "Lớp";
        summary.Cell(4, 2).Value = "Số học viên";
        summary.Cell(4, 3).Value = "Học phí tháng";
        summary.Cell(4, 4).Value = "Giảm";
        summary.Cell(4, 5).Value = "Nợ chuyển";
        summary.Cell(4, 6).Value = "Cần đóng";
        summary.Cell(4, 7).Value = "Đã đóng";
        summary.Cell(4, 8).Value = "Còn lại";
        summary.Range(4, 1, 4, 8).Style.Font.Bold = true;
        summary.Range(4, 1, 4, 8).Style.Fill.BackgroundColor = XLColor.LightGray;

        var summaryRow = 5;
        foreach (var group in classes)
        {
            summary.Cell(summaryRow, 1).Value = group.ClassName;
            summary.Cell(summaryRow, 2).Value = group.Students.Count;
            WriteTuitionAmounts(summary, summaryRow, 3, group.GrossAttendance, group.DiscountAmount, group.CarryOver, group.TotalDue, group.Paid, group.Remaining);
            summaryRow++;
        }

        if (classes.Count > 0)
        {
            summary.Cell(summaryRow, 1).Value = "Tổng cộng";
            summary.Cell(summaryRow, 1).Style.Font.Bold = true;
            summary.Cell(summaryRow, 2).Value = classes.Sum(group => group.Students.Count);
            summary.Cell(summaryRow, 2).Style.Font.Bold = true;
            WriteTuitionAmounts(
                summary,
                summaryRow,
                3,
                classes.Sum(group => group.GrossAttendance),
                classes.Sum(group => group.DiscountAmount),
                classes.Sum(group => group.CarryOver),
                classes.Sum(group => group.TotalDue),
                classes.Sum(group => group.Paid),
                classes.Sum(group => group.Remaining),
                bold: true);
            summary.Range(summaryRow, 1, summaryRow, 8).Style.Fill.BackgroundColor = XLColor.LightYellow;
        }

        summary.Column(1).Width = 28;
        summary.Column(2).Width = 14;
        for (var column = 3; column <= 8; column++)
        {
            summary.Column(column).Width = 16;
        }

        foreach (var group in classes)
        {
            var sheet = workbook.Worksheets.Add(GetUniqueSheetName(group.ClassName, usedSheetNames));
            sheet.Cell(1, 1).Value = group.ClassName;
            sheet.Cell(1, 1).Style.Font.Bold = true;
            sheet.Cell(1, 1).Style.Font.FontSize = 14;
            sheet.Range(1, 1, 1, 7).Merge();
            sheet.Cell(2, 1).Value = $"Tháng: {month:D2}/{year}";
            sheet.Cell(2, 1).Style.Font.Bold = true;

            sheet.Cell(4, 1).Value = "Họ tên";
            sheet.Cell(4, 2).Value = "Học phí tháng";
            sheet.Cell(4, 3).Value = "Giảm";
            sheet.Cell(4, 4).Value = "Nợ chuyển";
            sheet.Cell(4, 5).Value = "Cần đóng";
            sheet.Cell(4, 6).Value = "Đã đóng";
            sheet.Cell(4, 7).Value = "Còn lại";
            sheet.Range(4, 1, 4, 7).Style.Font.Bold = true;
            sheet.Range(4, 1, 4, 7).Style.Fill.BackgroundColor = XLColor.LightGray;

            var row = 5;
            foreach (var student in group.Students)
            {
                sheet.Cell(row, 1).Value = student.Name;
                WriteTuitionAmounts(sheet, row, 2, student.GrossAttendance, student.DiscountAmount, student.CarryOver, student.TotalDue, student.Paid, student.Remaining);
                row++;
            }

            sheet.Cell(row, 1).Value = "Tổng lớp";
            sheet.Cell(row, 1).Style.Font.Bold = true;
            WriteTuitionAmounts(sheet, row, 2, group.GrossAttendance, group.DiscountAmount, group.CarryOver, group.TotalDue, group.Paid, group.Remaining, bold: true);
            sheet.Range(row, 1, row, 7).Style.Fill.BackgroundColor = XLColor.LightYellow;

            sheet.Column(1).Width = 28;
            for (var column = 2; column <= 7; column++)
            {
                sheet.Column(column).Width = 16;
            }
        }

        if (classes.Count == 0)
        {
            summary.Cell(5, 1).Value = "Không có học phí học viên trong tháng này.";
        }

        workbook.SaveAs(filePath);
    }

    private static void WriteTuitionAmounts(
        IXLWorksheet sheet,
        int row,
        int startColumn,
        decimal gross,
        decimal discount,
        decimal carryOver,
        decimal due,
        decimal paid,
        decimal remaining,
        bool bold = false)
    {
        decimal[] amounts = [gross, discount, carryOver, due, paid, remaining];
        for (var index = 0; index < amounts.Length; index++)
        {
            var cell = sheet.Cell(row, startColumn + index);
            cell.Value = amounts[index];
            cell.Style.NumberFormat.Format = "#,##0";
            if (bold)
            {
                cell.Style.Font.Bold = true;
            }
        }
    }

    public void ExportCenterActivityByDateRange(
        DateTime fromDate,
        DateTime toDate,
        List<CenterAttendanceExportRow> attendance,
        List<CenterTimesheetExportRow> timesheets,
        string filePath)
    {
        using var workbook = new XLWorkbook();
        var fromText = fromDate.ToString("dd/MM/yyyy");
        var toText = toDate.ToString("dd/MM/yyyy");
        var rangeText = fromDate.Date == toDate.Date ? fromText : $"{fromText} - {toText}";

        var attendanceSheet = workbook.Worksheets.Add("Diem danh HS");
        attendanceSheet.Cell(1, 1).Value = "Điểm danh học viên";
        attendanceSheet.Cell(1, 1).Style.Font.Bold = true;
        attendanceSheet.Cell(1, 1).Style.Font.FontSize = 14;
        attendanceSheet.Range(1, 1, 1, 6).Merge();
        attendanceSheet.Cell(2, 1).Value = $"Khoảng ngày: {rangeText}";
        attendanceSheet.Cell(2, 1).Style.Font.Bold = true;

        attendanceSheet.Cell(4, 1).Value = "Ngày";
        attendanceSheet.Cell(4, 2).Value = "Lớp";
        attendanceSheet.Cell(4, 3).Value = "Ca";
        attendanceSheet.Cell(4, 4).Value = "Học viên";
        attendanceSheet.Cell(4, 5).Value = "Trạng thái";
        attendanceSheet.Cell(4, 6).Value = "Giáo viên";
        attendanceSheet.Range(4, 1, 4, 6).Style.Font.Bold = true;
        attendanceSheet.Range(4, 1, 4, 6).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 5;
        foreach (var item in attendance)
        {
            attendanceSheet.Cell(row, 1).Value = item.SessionDate.ToString("dd/MM/yyyy");
            attendanceSheet.Cell(row, 2).Value = item.ClassName;
            attendanceSheet.Cell(row, 3).Value = item.ShiftNumber;
            attendanceSheet.Cell(row, 4).Value = item.StudentName;
            attendanceSheet.Cell(row, 5).Value = item.Status;
            attendanceSheet.Cell(row, 6).Value = item.TeacherName;
            row++;
        }

        attendanceSheet.Column(1).Width = 14;
        attendanceSheet.Column(2).Width = 22;
        attendanceSheet.Column(3).Width = 8;
        attendanceSheet.Column(4).Width = 28;
        attendanceSheet.Column(5).Width = 14;
        attendanceSheet.Column(6).Width = 24;

        var timesheetSheet = workbook.Worksheets.Add("Cham cong GV");
        timesheetSheet.Cell(1, 1).Value = "Chấm công giáo viên";
        timesheetSheet.Cell(1, 1).Style.Font.Bold = true;
        timesheetSheet.Cell(1, 1).Style.Font.FontSize = 14;
        timesheetSheet.Range(1, 1, 1, 5).Merge();
        timesheetSheet.Cell(2, 1).Value = $"Khoảng ngày: {rangeText}";
        timesheetSheet.Cell(2, 1).Style.Font.Bold = true;

        timesheetSheet.Cell(4, 1).Value = "Ngày";
        timesheetSheet.Cell(4, 2).Value = "Giáo viên";
        timesheetSheet.Cell(4, 3).Value = "Ca";
        timesheetSheet.Cell(4, 4).Value = "Trạng thái";
        timesheetSheet.Cell(4, 5).Value = "Ghi chú";
        timesheetSheet.Range(4, 1, 4, 5).Style.Font.Bold = true;
        timesheetSheet.Range(4, 1, 4, 5).Style.Fill.BackgroundColor = XLColor.LightGray;

        row = 5;
        foreach (var item in timesheets)
        {
            timesheetSheet.Cell(row, 1).Value = item.WorkDate.ToString("dd/MM/yyyy");
            timesheetSheet.Cell(row, 2).Value = item.TeacherName;
            timesheetSheet.Cell(row, 3).Value = item.ShiftNumber;
            timesheetSheet.Cell(row, 4).Value = item.IsPresent ? "Có mặt" : "Vắng";
            timesheetSheet.Cell(row, 5).Value = item.Note ?? "";
            row++;
        }

        timesheetSheet.Column(1).Width = 14;
        timesheetSheet.Column(2).Width = 24;
        timesheetSheet.Column(3).Width = 8;
        timesheetSheet.Column(4).Width = 14;
        timesheetSheet.Column(5).Width = 40;

        WriteTeacherTimesheetSummary(timesheetSheet, timesheets, startRow: 4, startColumn: 7);

        workbook.SaveAs(filePath);
    }

    private static void WriteTeacherTimesheetSummary(
        IXLWorksheet sheet,
        IReadOnlyList<CenterTimesheetExportRow> timesheets,
        int startRow,
        int startColumn)
    {
        var lastColumn = startColumn + 3;
        sheet.Cell(startRow - 1, startColumn).Value = "Tổng hợp theo giáo viên";
        sheet.Cell(startRow - 1, startColumn).Style.Font.Bold = true;

        sheet.Cell(startRow, startColumn).Value = "Giáo viên";
        sheet.Cell(startRow, startColumn + 1).Value = "Tổng ca MN";
        sheet.Cell(startRow, startColumn + 2).Value = "Tổng ca TT";
        sheet.Cell(startRow, startColumn + 3).Value = "Tổng tiền";
        var header = sheet.Range(startRow, startColumn, startRow, lastColumn);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.LightGray;

        var teachers = timesheets
            .Where(t => t.IsPresent)
            .GroupBy(t => (t.TeacherId, t.TeacherName))
            .Select(g => new
            {
                g.Key.TeacherName,
                PreschoolShifts = g.Count(t => t.IsPreschoolShift),
                CenterShifts = g.Count(t => !t.IsPreschoolShift),
                TotalPay = g.Sum(t => t.ShiftPay)
            })
            .OrderBy(t => t.TeacherName)
            .ToList();

        var row = startRow + 1;
        foreach (var teacher in teachers)
        {
            sheet.Cell(row, startColumn).Value = teacher.TeacherName;
            sheet.Cell(row, startColumn + 1).Value = teacher.PreschoolShifts;
            sheet.Cell(row, startColumn + 2).Value = teacher.CenterShifts;
            sheet.Cell(row, startColumn + 3).Value = teacher.TotalPay;
            sheet.Cell(row, startColumn + 3).Style.NumberFormat.Format = "#,##0";
            row++;
        }

        sheet.Cell(row, startColumn).Value = "Tổng cộng";
        sheet.Cell(row, startColumn + 1).Value = teachers.Sum(t => t.PreschoolShifts);
        sheet.Cell(row, startColumn + 2).Value = teachers.Sum(t => t.CenterShifts);
        sheet.Cell(row, startColumn + 3).Value = teachers.Sum(t => t.TotalPay);
        sheet.Cell(row, startColumn + 3).Style.NumberFormat.Format = "#,##0";
        var totalRow = sheet.Range(row, startColumn, row, lastColumn);
        totalRow.Style.Font.Bold = true;
        totalRow.Style.Fill.BackgroundColor = XLColor.LightYellow;

        sheet.Column(startColumn).Width = 24;
        sheet.Column(startColumn + 1).Width = 12;
        sheet.Column(startColumn + 2).Width = 12;
        sheet.Column(startColumn + 3).Width = 16;
    }

    public byte[] BuildTeacherClassAttendanceWorkbook(
        int year,
        int month,
        IReadOnlyList<ClassInfo> classes,
        IReadOnlyList<CenterAttendanceExportRow> attendanceRows,
        IReadOnlyDictionary<int, IReadOnlyList<ClassStudentEvaluationRow>>? evaluationsByClassId = null)
    {
        using var workbook = new XLWorkbook();
        var monthText = $"Tháng {month:D2}/{year}";
        var usedSheetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (classes.Count == 0)
        {
            var emptySheet = workbook.Worksheets.Add("Diem danh");
            emptySheet.Cell(1, 1).Value = "Không có lớp học trong tháng này.";
            emptySheet.Cell(1, 1).Style.Font.Bold = true;
        }
        else
        {
            foreach (var classInfo in classes.OrderBy(c => c.ClassName))
            {
                var sheetName = GetUniqueSheetName(classInfo.ClassName, usedSheetNames);
                var worksheet = workbook.Worksheets.Add(sheetName);
                IReadOnlyList<ClassStudentEvaluationRow>? evaluations = null;
                evaluationsByClassId?.TryGetValue(classInfo.Id, out evaluations);
                WriteClassAttendanceSheet(
                    worksheet,
                    classInfo.ClassName,
                    monthText,
                    attendanceRows.Where(r => r.ClassId == classInfo.Id),
                    evaluations ?? Array.Empty<ClassStudentEvaluationRow>());
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public void ExportTeacherClassAttendanceForMonth(
        int year,
        int month,
        IReadOnlyList<ClassInfo> classes,
        IReadOnlyList<CenterAttendanceExportRow> attendanceRows,
        string filePath)
    {
        var bytes = BuildTeacherClassAttendanceWorkbook(year, month, classes, attendanceRows);
        File.WriteAllBytes(filePath, bytes);
    }

    private static void WriteClassAttendanceSheet(
        IXLWorksheet worksheet,
        string className,
        string monthText,
        IEnumerable<CenterAttendanceExportRow> rows,
        IReadOnlyList<ClassStudentEvaluationRow> evaluations)
    {
        worksheet.Cell(1, 1).Value = $"Điểm danh - {className}";
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Range(1, 1, 1, 4).Merge();
        worksheet.Cell(2, 1).Value = monthText;
        worksheet.Cell(2, 1).Style.Font.Bold = true;

        worksheet.Cell(4, 1).Value = "Ngày";
        worksheet.Cell(4, 2).Value = "Ca";
        worksheet.Cell(4, 3).Value = "Học viên";
        worksheet.Cell(4, 4).Value = "Trạng thái";
        worksheet.Range(4, 1, 4, 4).Style.Font.Bold = true;
        worksheet.Range(4, 1, 4, 4).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 5;
        foreach (var item in rows)
        {
            worksheet.Cell(row, 1).Value = item.SessionDate.ToString("dd/MM/yyyy");
            worksheet.Cell(row, 2).Value = item.ShiftNumber;
            worksheet.Cell(row, 3).Value = item.StudentName;
            worksheet.Cell(row, 4).Value = item.Status;
            row++;
        }

        row += 2;
        worksheet.Cell(row, 1).Value = $"Nhận xét / Điểm - {className}";
        worksheet.Cell(row, 1).Style.Font.Bold = true;
        worksheet.Cell(row, 1).Style.Font.FontSize = 13;
        worksheet.Range(row, 1, row, 4).Merge();
        row++;

        worksheet.Cell(row, 1).Value = monthText;
        worksheet.Cell(row, 1).Style.Font.Bold = true;
        row += 2;

        worksheet.Cell(row, 1).Value = "Học viên";
        worksheet.Cell(row, 2).Value = "Điểm";
        worksheet.Cell(row, 3).Value = "Nhận xét";
        worksheet.Cell(row, 4).Value = "Trạng thái";
        worksheet.Range(row, 1, row, 4).Style.Font.Bold = true;
        worksheet.Range(row, 1, row, 4).Style.Fill.BackgroundColor = XLColor.LightGray;
        row++;

        if (evaluations.Count == 0)
        {
            worksheet.Cell(row, 1).Value = "Chưa có dữ liệu nhận xét trong tháng này.";
            worksheet.Range(row, 1, row, 4).Merge();
            row++;
        }
        else
        {
            foreach (var item in evaluations.OrderBy(x => x.FullName))
            {
                var hasComment = !string.IsNullOrWhiteSpace(item.NhanXet);
                worksheet.Cell(row, 1).Value = item.FullName;
                worksheet.Cell(row, 2).Value = string.IsNullOrWhiteSpace(item.Diem) ? "—" : item.Diem;
                worksheet.Cell(row, 3).Value = string.IsNullOrWhiteSpace(item.NhanXet) ? "—" : item.NhanXet;
                worksheet.Cell(row, 4).Value = hasComment ? "Đã có nhận xét" : "Thiếu nhận xét";
                if (!hasComment)
                {
                    worksheet.Cell(row, 4).Style.Font.FontColor = XLColor.Red;
                }

                row++;
            }
        }

        worksheet.Column(1).Width = 28;
        worksheet.Column(2).Width = 12;
        worksheet.Column(3).Width = 50;
        worksheet.Column(4).Width = 18;
    }

    private static string GetUniqueSheetName(string className, ISet<string> usedSheetNames)
    {
        var baseName = SanitizeSheetName(className);
        if (usedSheetNames.Add(baseName))
        {
            return baseName;
        }

        for (var index = 2; index < 100; index++)
        {
            var suffix = $"_{index}";
            var trimmedBase = baseName;
            if (trimmedBase.Length + suffix.Length > 31)
            {
                trimmedBase = trimmedBase[..(31 - suffix.Length)];
            }

            var candidate = $"{trimmedBase}{suffix}";
            if (usedSheetNames.Add(candidate))
            {
                return candidate;
            }
        }

        var fallback = $"Lop_{usedSheetNames.Count + 1}";
        usedSheetNames.Add(fallback);
        return fallback;
    }

    private static string SanitizeSheetName(string name)
    {
        var sanitized = name
            .Replace('\\', '_')
            .Replace('/', '_')
            .Replace('*', '_')
            .Replace('?', '_')
            .Replace(':', '_')
            .Replace('[', '_')
            .Replace(']', '_')
            .Trim();

        if (string.IsNullOrWhiteSpace(sanitized))
        {
            sanitized = "Lop";
        }

        return sanitized.Length > 31 ? sanitized[..31] : sanitized;
    }
}
