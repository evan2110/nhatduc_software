using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Core.Tests;

public class GeminiHomeworkRequestTests
{
    [Fact]
    public void Endpoint_UsesTheConfiguredModel()
    {
        Assert.Equal(
            "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent",
            GeminiHomeworkRequest.Endpoint("gemini-2.5-flash"));
    }

    [Theory]
    [InlineData("https://gemini-proxy.example.workers.dev", "https://gemini-proxy.example.workers.dev")]
    [InlineData("https://gemini-proxy.example.workers.dev/ ", "https://gemini-proxy.example.workers.dev")]
    [InlineData(null, GeminiHomeworkRequest.DefaultBaseUrl)]
    [InlineData("", GeminiHomeworkRequest.DefaultBaseUrl)]
    [InlineData("not a url", GeminiHomeworkRequest.DefaultBaseUrl)]
    [InlineData("http://insecure.example.com", GeminiHomeworkRequest.DefaultBaseUrl)]
    public void BaseUrl_UsesAnHttpsProxyOrFallsBackToGoogle(string? configured, string expected)
    {
        Assert.Equal(expected, GeminiHomeworkRequest.BaseUrl(configured));
    }

    [Fact]
    public void Endpoint_GoesThroughTheProxyWhenConfigured()
    {
        Assert.Equal(
            "https://gemini-proxy.example.workers.dev/v1beta/models/gemini-2.5-flash:generateContent",
            GeminiHomeworkRequest.Endpoint("https://gemini-proxy.example.workers.dev/", "gemini-2.5-flash"));
    }
}
