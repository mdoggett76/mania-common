using System.Net;

namespace Mania.Common.Ai.Tests;

public class OpenAiChatTests
{
    /// <summary>Answers each request from a script, and keeps what was asked.</summary>
    private sealed class Script(params (HttpStatusCode Status, string Body)[] answers) : HttpMessageHandler
    {
        private int _next;

        public List<(Uri Uri, string? Key, string Body)> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add((request.RequestUri!, request.Headers.Authorization?.Parameter,
                request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            var (status, body) = answers[Math.Min(_next++, answers.Length - 1)];
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    [Fact]
    public async Task Nothing_is_sent_without_a_model_or_to_an_unsafe_address()
    {
        var script = new Script((HttpStatusCode.OK, "{}"));
        var http = new HttpClient(script);
        await Assert.ThrowsAsync<AiChatException>(() => new OpenAiChat(http, "X", "https://api.example.com/v1", "k", " ").AskAsync("s", "u", "n", "{}", 0, CancellationToken.None));
        // A key is never sent over plain http to somewhere on the internet.
        await Assert.ThrowsAsync<AiChatException>(() => new OpenAiChat(http, "X", "http://api.example.com/v1", "k", "m").AskAsync("s", "u", "n", "{}", 0, CancellationToken.None));
        await Assert.ThrowsAsync<AiChatException>(() => new OpenAiChat(http, "X", "not an address", "k", "m").ModelsAsync(CancellationToken.None));
        Assert.Empty(script.Asked);

        Assert.NotNull(OpenAiChat.Endpoint("http://localhost:1234/v1", "/models"));
        Assert.NotNull(OpenAiChat.Endpoint("http://192.168.1.20:11434/v1/", "/models"));
        Assert.Null(OpenAiChat.Endpoint("ftp://localhost/v1", "/models"));
    }

    [Fact]
    public void Models_are_listed_without_the_ones_that_cannot_chat()
    {
        Assert.Equal(["gpt-chat", "o-small"], OpenAiChat.ParseModels("""
            {"object":"list","data":[{"id":"o-small"},{"id":"text-embedding-3"},{"id":"gpt-chat"},{"id":"whisper-1"},{"id":"gpt-chat"},{"nothing":1}]}
            """));
        // Gemini's own form of the list.
        Assert.Equal(["gemini-flash"], OpenAiChat.ParseModels("""{"models":[{"name":"models/gemini-flash"},{"name":"models/imagen-4"}]}"""));
        Assert.Empty(OpenAiChat.ParseModels("not json"));
        Assert.Equal("Model overloaded", OpenAiChat.Problem("""[{"error":{"message":"Model overloaded"}}]"""));
    }

    [Fact]
    public void A_picture_answer_is_read_with_or_without_a_data_prefix()
    {
        Assert.Equal([1, 2, 3], OpenAiChat.Picture("""{"data":[{"b64_json":"AQID"}]}"""));
        Assert.Equal([1, 2, 3], OpenAiChat.Picture("""{"data":[{"b64_json":"data:image/png;base64,AQID"}]}"""));
        Assert.Null(OpenAiChat.Picture("""{"data":[]}"""));
        Assert.Null(OpenAiChat.Picture("not json"));
    }
}
