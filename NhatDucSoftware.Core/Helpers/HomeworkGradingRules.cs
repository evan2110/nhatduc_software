namespace NhatDucSoftware.Core.Helpers;

public static class HomeworkGradingRules
{
    public static bool TryValidateCreate(string? title, string? prompt, string? kind, out string error)
    {
        if (string.IsNullOrWhiteSpace(title) || HomeworkPromptHtml.IsBlank(prompt))
        {
            error = "Nhập tên bài và đề bài.";
            return false;
        }

        if (kind is not ("Written" or "Speaking"))
        {
            error = "Chọn loại bài viết hoặc bài nói.";
            return false;
        }

        error = "";
        return true;
    }

    public static bool CanGrade(string kind, string? answerKeyText, string? answerKeyDriveFileId, out string error)
    {
        if (kind == "Written"
            && string.IsNullOrWhiteSpace(answerKeyText)
            && string.IsNullOrWhiteSpace(answerKeyDriveFileId))
        {
            error = "Bài viết cần đáp án trước khi chấm.";
            return false;
        }

        error = "";
        return true;
    }

    public const string ScoreRequiredMessage = "Hãy nhập điểm trước khi lưu nhận xét hoặc phiếu chấm.";

    // A grade with a comment or report but no score looks finished to the teacher yet counts as ungraded everywhere else.
    public static bool CanSaveGrade(decimal? score, string? shortComment, string? reportText, out string error)
    {
        if (score is null && (!string.IsNullOrWhiteSpace(shortComment) || !string.IsNullOrWhiteSpace(reportText)))
        {
            error = ScoreRequiredMessage;
            return false;
        }

        error = "";
        return true;
    }

    public static bool CanAccess(bool teachesClass, bool studentInClass, out string error)
    {
        if (!teachesClass)
        {
            error = "Bạn không dạy lớp này.";
            return false;
        }

        if (!studentInClass)
        {
            error = "Học viên không thuộc lớp này.";
            return false;
        }

        error = "";
        return true;
    }
}
