using System.Net;
using System.Text;
using PSI.Core.IntentResolvers;
using PSI.Core.Models;
using PSI.Core.TaskPacks;

namespace PSI.Core.Tests;

public sealed class OpenAiCompatibleTaskIntentResolverTests
{
    [Fact]
    public async Task ParsesStructuredProposalAndPreservesTypedInput()
    {
        var handler = new StubHandler(_ => JsonResponse(
            """{"choices":[{"message":{"content":"{\"status\":\"proposal\",\"taskId\":\"entra.user.lookup\",\"inputs\":{\"userIdentifier\":\"alexis@example.com\"},\"questions\":[]}"}}]}"""));
        using var client = new HttpClient(handler);
        var resolver = new OpenAiCompatibleTaskIntentResolver(
            client, new Uri("http://localhost:1234/v1/chat/completions"), "local-model");

        var result = await resolver.ResolveAsync(
            "Check alexis@example.com", EntraIdTaskPack.Create());

        Assert.Equal(IntentResolutionStatus.Proposal, result.Status);
        Assert.Equal("entra.user.lookup", result.Proposal!.TaskId);
        Assert.Equal("alexis@example.com",
            result.Proposal.Inputs["userIdentifier"].GetString());
        Assert.Contains("\"response_format\":{\"type\":\"json_object\"}",
            handler.LastRequestBody);
    }

    [Fact]
    public async Task ReturnsClarificationQuestions()
    {
        var handler = new StubHandler(_ => JsonResponse(
            """{"choices":[{"message":{"content":"{\"status\":\"clarificationRequired\",\"taskId\":\"entra.user.lookup\",\"inputs\":{},\"questions\":[\"Which user?\" ]}"}}]}"""));
        using var client = new HttpClient(handler);
        var resolver = new OpenAiCompatibleTaskIntentResolver(
            client, new Uri("https://provider.example/v1/chat/completions"), "model");

        var result = await resolver.ResolveAsync("Check user", EntraIdTaskPack.Create());

        Assert.Equal(IntentResolutionStatus.ClarificationRequired, result.Status);
        Assert.Equal("Which user?", Assert.Single(result.ClarifyingQuestions));
    }

    [Fact]
    public async Task SendsApiKeyOnlyAsAuthorizationHeader()
    {
        var handler = new StubHandler(_ => JsonResponse(
            """{"choices":[{"message":{"content":"{\"status\":\"unsupported\",\"taskId\":null,\"inputs\":{},\"questions\":[]}"}}]}"""));
        using var client = new HttpClient(handler);
        var resolver = new OpenAiCompatibleTaskIntentResolver(
            client, new Uri("https://provider.example/v1/chat/completions"), "model", "secret-test-key");

        await resolver.ResolveAsync("Do something unsupported", EntraIdTaskPack.Create());

        Assert.Equal("Bearer secret-test-key", handler.Authorization);
        Assert.DoesNotContain("secret-test-key", handler.LastRequestBody);
    }

    [Fact]
    public void RejectsPlainHttpNonLoopbackEndpoint()
    {
        using var client = new HttpClient(new StubHandler(_ => JsonResponse("{}")));

        Assert.Throws<ArgumentException>(() =>
            new OpenAiCompatibleTaskIntentResolver(
                client, new Uri("http://provider.example/v1/chat/completions"), "model"));
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
        : HttpMessageHandler
    {
        public string LastRequestBody { get; private set; } = string.Empty;
        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            Authorization = request.Headers.Authorization?.ToString();
            return responseFactory(request);
        }
    }
}
