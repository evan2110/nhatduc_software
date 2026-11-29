using ModelContextProtocol;
using NhatDucSoftware.Core.Helpers;

namespace NhatDucSoftware.Mcp.Tools;

internal static class ToolRunner
{
    /// <summary>
    /// Lỗi nghiệp vụ (InvalidOperationException) được trả nguyên văn cho model qua McpException;
    /// lỗi khác để SDK xử lý như lỗi nội bộ.
    /// </summary>
    public static T Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (InvalidOperationException ex)
        {
            throw new McpException(ex.Message);
        }
    }

    /// <summary>Tháng/năm mặc định là tháng hiện tại theo giờ Việt Nam.</summary>
    public static (int Year, int Month) ResolveMonth(int? year, int? month)
    {
        var today = VietnamDate.Today;
        var y = year ?? today.Year;
        var m = month ?? today.Month;
        if (m is < 1 or > 12)
        {
            throw new InvalidOperationException($"Tháng {m} không hợp lệ (1–12).");
        }

        if (y is < 2000 or > 2100)
        {
            throw new InvalidOperationException($"Năm {y} không hợp lệ.");
        }

        return (y, m);
    }
}
