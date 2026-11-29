using System.Net;
using System.Text;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Core.Tests;

public class HomeworkResultMessageTests
{
    [Fact]
    public void BuildLink_KeepsTheScoreAndAnswerOffTheGroupMessage()
    {
        var text = HomeworkResultMessage.BuildLink("TOÁN THCS LỚP 7", "Homework", "An", "https://nhatduc.example/p/abc123");

        Assert.Contains("PHIẾU CHẤM", text);
        Assert.Contains("Học viên: An", text);
        Assert.Contains("Xem điểm và đáp án: https://nhatduc.example/p/abc123", text);
        Assert.DoesNotContain("Điểm:", text);
        Assert.DoesNotContain("Nhận xét", text);
        Assert.DoesNotContain("Đáp án đúng", text);
    }

    [Fact]
    public void Build_SendsOnlyTheSlipWhenAReportExists()
    {
        var text = HomeworkResultMessage.Build("Grade 2A", "Unit 3", "Ngân Hà", 8.5m, "Đọc rõ", "PHIẾU CHẤM & SỬA BÀI\nĐiểm: 10/10");

        Assert.Equal("PHIẾU CHẤM & SỬA BÀI\nĐiểm: 10/10", text);
        Assert.DoesNotContain("KẾT QUẢ BÀI TẬP", text);
        Assert.DoesNotContain("Đáp án", text);
    }

    [Fact]
    public void Build_OmitsTheWorkDetailSoTheGroupDoesNotSeeTheAnswerKey()
    {
        var report = """
            PHIẾU CHẤM & SỬA BÀI
            Học viên: An
            Điểm: 8.0/10

            Chi tiết bài làm:

            1. Đề bài: Were you at / in home.
            Đáp án đúng: at
            Kết quả: Đúng.

            Nhận xét chung:
            Làm tốt.
            """;

        var text = HomeworkResultMessage.Build("Lớp 7", "Homework", "An", 8m, "Tốt", report);

        Assert.Contains("PHIẾU CHẤM & SỬA BÀI", text);
        Assert.Contains("Điểm: 8.0/10", text);
        Assert.Contains("Nhận xét chung:", text);
        Assert.Contains("Làm tốt.", text);
        Assert.DoesNotContain("Chi tiết bài làm", text);
        Assert.DoesNotContain("Đáp án đúng", text);
    }

    [Fact]
    public void Build_OmitsAShortChiTietHeadingFromTheGroupSlip()
    {
        var report = """
            PHIẾU CHẤM & SỬA BÀI
            Học viên: NGUYỄN THỊ NHƯ Ý
            Lớp: TOÁN THCS LỚP 7
            Bài: Homework 07/11
            Điểm: 10/10

            Chi tiết:

            1. Đề: Were you at / in home yesterday morning.
            Bài làm: at
            Đáp án đúng: at
            Nhận xét: Đúng

            Nhận xét chung: Học viên đã hoàn thành bài tập rất tốt.
            """;

        var text = HomeworkResultMessage.Build("TOÁN THCS LỚP 7", "Homework 07/11", "NGUYỄN THỊ NHƯ Ý", 10m, "Tốt", report);

        Assert.Contains("PHIẾU CHẤM & SỬA BÀI", text);
        Assert.Contains("Điểm: 10/10", text);
        Assert.Contains("Nhận xét chung: Học viên đã hoàn thành bài tập rất tốt.", text);
        Assert.DoesNotContain("Chi tiết", text);
        Assert.DoesNotContain("Đáp án đúng", text);
        Assert.DoesNotContain("Were you at", text);
    }

    [Fact]
    public void Build_OmitsNumberedAnswerItemsWhenTheHeadingIsMissing()
    {
        var report = """
            PHIẾU CHẤM & SỬA BÀI
            Điểm: 9/10

            1. Đề: Choose in or on.
            Đáp án đúng: in

            Nhận xét chung: Ổn.
            """;

        var text = HomeworkResultMessage.Build("Lớp 7", "Homework", "An", 9m, "Ổn", report);

        Assert.Contains("Điểm: 9/10", text);
        Assert.Contains("Nhận xét chung: Ổn.", text);
        Assert.DoesNotContain("Đáp án đúng", text);
    }

    [Fact]
    public void Build_UsesAShortFallbackWhenTheSlipIsEmpty()
    {
        var text = HomeworkResultMessage.Build("Grade 2A", "Unit 3", "Ngân Hà", null, "  ", "");

        Assert.Contains("Lớp: Grade 2A", text);
        Assert.Contains("Điểm: Chưa có điểm", text);
        Assert.DoesNotContain("KẾT QUẢ BÀI TẬP", text);
        Assert.DoesNotContain("Nhận xét:", text);
    }

    [Fact]
    public void Split_KeepsAMessageWithinTheZaloLimit()
    {
        var text = new string('a', 2000);

        var parts = HomeworkResultMessage.Split(text);

        Assert.Single(parts);
        Assert.Equal(2000, parts[0].Length);
    }

    [Fact]
    public void Split_BreaksOnANewlineBeforeCuttingAWord()
    {
        var line = new string('a', 1000);
        var text = line + "\n" + line + "\n" + line;

        var parts = HomeworkResultMessage.Split(text);

        Assert.Equal(3, parts.Count);
        Assert.All(parts, part => Assert.True(part.Length <= 2000));
        Assert.Equal(line, parts[0]);
        Assert.Equal(line, parts[2]);
    }

    [Fact]
    public void Split_CutsAt2000WhenThereIsNoNewline()
    {
        var text = new string('b', 2001);

        var parts = HomeworkResultMessage.Split(text);

        Assert.Equal(2, parts.Count);
        Assert.Equal(2000, parts[0].Length);
        Assert.Equal("b", parts[1]);
    }
}

public class ZaloBotClientTests
{
    [Fact]
    public async Task SendTextAsync_PostsEachChunkToTheOwnerChat()
    {
        var handler = new RecordingHandler();
        var client = new ZaloBotClient(new HttpClient(handler), "test-token", "chat-1");

        await client.SendTextAsync(new string('c', 2001));

        Assert.Equal(2, handler.Bodies.Count);
        Assert.All(handler.Requests, request => Assert.Equal(
            "https://bot-api.zaloplatforms.com/bottest-token/sendMessage",
            request));
        Assert.Contains("\"chat_id\":\"chat-1\"", handler.Bodies[0]);
        Assert.Equal(2000, ReadText(handler.Bodies[0]).Length);
        Assert.Equal("c", ReadText(handler.Bodies[1]));
    }

    [Fact]
    public async Task SendTextAsync_DoesNotCallZaloWhenTheBotIsNotConfigured()
    {
        var handler = new RecordingHandler();
        var client = new ZaloBotClient(new HttpClient(handler), "", "chat-1");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.SendTextAsync("Xin chào"));

        Assert.Equal("Chưa cấu hình Zalo Bot.", ex.Message);
        Assert.Empty(handler.Bodies);
    }

    [Fact]
    public async Task SendTextAsync_ReportsARejectedMessageWithoutTheToken()
    {
        var handler = new RecordingHandler
        {
            ResponseBody = """{"ok":false,"description":"The chat_id is invaild","error_code":410}"""
        };
        var client = new ZaloBotClient(new HttpClient(handler), "secret-token", "chat-1");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.SendTextAsync("Xin chào"));

        Assert.Equal("Zalo chưa nhận được tin kết quả.", ex.Message);
        Assert.DoesNotContain("secret-token", ex.Message);
    }

    [Fact]
    public async Task SendTextToAsync_SendsTextStylesOnlyWhenGiven()
    {
        var handler = new RecordingHandler();
        var client = new ZaloBotClient(new HttpClient(handler), "test-token", "chat-1");

        await client.SendTextToAsync("chat-1", "Xin chào", [new ZaloTextStyle(0, 3, ["b", "c_db342e"])]);
        await client.SendTextToAsync("chat-1", "Xin chào");

        Assert.Contains("\"text_styles\":[{\"start\":0,\"len\":3,\"st\":[\"b\",\"c_db342e\"]}]", handler.Bodies[0]);
        Assert.DoesNotContain("text_styles", handler.Bodies[1]);
    }

    [Fact]
    public async Task SendTextToAsync_DropsStylesWhenTheTextIsSplit()
    {
        var handler = new RecordingHandler();
        var client = new ZaloBotClient(new HttpClient(handler), "test-token", "chat-1");

        await client.SendTextToAsync("chat-1", new string('c', 2001), [new ZaloTextStyle(0, 3, ["b"])]);

        Assert.All(handler.Bodies, body => Assert.DoesNotContain("text_styles", body));
    }

    private static string ReadText(string body)
    {
        using var document = System.Text.Json.JsonDocument.Parse(body);
        return document.RootElement.GetProperty("text").GetString() ?? "";
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Bodies { get; } = new();
        public List<string> Requests { get; } = new();
        public string ResponseBody { get; set; } = """{"ok":true,"result":{},"error_code":0}""";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri?.AbsoluteUri ?? "");
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ResponseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
