using System.Net;
using System.Text;
using System.Text.Json;
using CAP_Core.Feedback;
using CAP_Core.Feedback.Relay;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.Relay;

/// <summary>The relay client against a fake HTTP handler: no network.</summary>
public class FeedbackRelayClientTests
{
    private static readonly Uri Endpoint = new("https://relay.example/report");

    private static FeedbackPayload Payload() => FeedbackPayloadBuilder.Build(new FeedbackReport(Guid.NewGuid(),
        FeedbackCategory.Bug, "It broke", Screenshot: new FeedbackAttachment("screenshot.png", "image/png", [0x89, 0x50, 0x4e, 0x47])));

    private static (FeedbackRelayClient Client, FakeHandler Handler) Create(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer,
        TimeSpan? timeout = null)
    {
        var handler = new FakeHandler(answer);
        return (new FeedbackRelayClient(new HttpClient(handler), Endpoint, "Lunima 9.9.9", timeout), handler);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Created_PostsTheContractOnce_AndReturnsTheIssueLink()
    {
        var (client, handler) = Create((_, _) => Task.FromResult(Json(HttpStatusCode.Created,
            """{"issue_url":"https://github.com/aignermax/Lunima/issues/7","issue_number":7,"duplicate":false}""")));
        var payload = Payload();

        var result = await client.SendAsync(payload, CancellationToken.None);

        result.Status.ShouldBe(FeedbackSendStatus.Created);
        result.IssueUrl.ShouldBe("https://github.com/aignermax/Lunima/issues/7");
        handler.Requests.Count.ShouldBe(1);
        handler.Requests[0].Method.ShouldBe(HttpMethod.Post);
        handler.Requests[0].Uri.ShouldBe(Endpoint);
        using var sent = JsonDocument.Parse(handler.Requests[0].Body);
        sent.RootElement.GetProperty("schema").GetInt32().ShouldBe(FeedbackRelayContract.SchemaVersion);
        sent.RootElement.GetProperty("report_id").GetString().ShouldBe(payload.ReportId.ToString("D"));
        sent.RootElement.GetProperty("category").GetString().ShouldBe("bug");
        sent.RootElement.GetProperty("client").GetString().ShouldBe("Lunima 9.9.9");
        sent.RootElement.TryGetProperty("labels", out _).ShouldBeFalse("the relay decides the labels, never the client");
        var attachment = sent.RootElement.GetProperty("attachments")[0];
        attachment.GetProperty("file_name").GetString().ShouldBe("screenshot.png");
        Convert.FromBase64String(attachment.GetProperty("content_base64").GetString()!).ShouldBe(new byte[] { 0x89, 0x50, 0x4e, 0x47 });
    }

    [Fact]
    public async Task Duplicate_IsStillCreated_WithTheFirstLink()
    {
        var (client, _) = Create((_, _) => Task.FromResult(Json(HttpStatusCode.OK,
            """{"issue_url":"https://github.com/aignermax/Lunima/issues/7","duplicate":true}""")));

        var result = await client.SendAsync(Payload(), CancellationToken.None);

        result.Status.ShouldBe(FeedbackSendStatus.Created);
        result.IssueUrl.ShouldEndWith("/issues/7");
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, FeedbackFailure.Rejected)]
    [InlineData(HttpStatusCode.Conflict, FeedbackFailure.Rejected)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, FeedbackFailure.TooLarge)]
    [InlineData(HttpStatusCode.TooManyRequests, FeedbackFailure.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, FeedbackFailure.Server)]
    [InlineData(HttpStatusCode.BadGateway, FeedbackFailure.Server)]
    public async Task ErrorStatus_IsClassified_WithTheRelayMessage(HttpStatusCode status, FeedbackFailure expected)
    {
        var (client, _) = Create((_, _) => Task.FromResult(Json(status, """{"error":"x","message":"Relay says no."}""")));

        var result = await client.SendAsync(Payload(), CancellationToken.None);

        result.Status.ShouldBe(FeedbackSendStatus.Failed);
        result.Failure.ShouldBe(expected);
        result.Detail.ShouldBe("Relay says no.");
    }

    [Theory]
    [InlineData("""{"issue_url":"http://github.com/x/issues/1"}""")]
    [InlineData("""{"duplicate":false}""")]
    [InlineData("not json")]
    public async Task SuccessWithoutAnHttpsLink_IsAServerFailure(string answer)
    {
        var (client, _) = Create((_, _) => Task.FromResult(Json(HttpStatusCode.Created, answer)));

        var result = await client.SendAsync(Payload(), CancellationToken.None);

        result.Failure.ShouldBe(FeedbackFailure.Server);
    }

    [Fact]
    public async Task NoAnswerInTime_IsATimeout()
    {
        var (client, _) = Create(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Json(HttpStatusCode.Created, "{}");
        }, TimeSpan.FromMilliseconds(50));

        var result = await client.SendAsync(Payload(), CancellationToken.None);

        result.Failure.ShouldBe(FeedbackFailure.Timeout);
    }

    [Fact]
    public async Task UserCancel_IsCancelled_NotATimeout()
    {
        using var cancel = new CancellationTokenSource();
        var (client, _) = Create(async (_, token) =>
        {
            cancel.Cancel();
            await Task.Delay(Timeout.Infinite, token);
            return Json(HttpStatusCode.Created, "{}");
        });

        var result = await client.SendAsync(Payload(), cancel.Token);

        result.Failure.ShouldBe(FeedbackFailure.Cancelled);
    }

    [Fact]
    public async Task NetworkError_IsANetworkFailure()
    {
        var (client, _) = Create((_, _) => throw new HttpRequestException("No route to host"));

        var result = await client.SendAsync(Payload(), CancellationToken.None);

        result.Failure.ShouldBe(FeedbackFailure.Network);
        result.Detail.ShouldBe("No route to host");
    }

    [Theory]
    [InlineData("http://relay.example/report")]
    [InlineData("file:///etc/passwd")]
    public void NonHttpsEndpoint_IsRefused(string endpoint) =>
        Should.Throw<ArgumentException>(() => new FeedbackRelayClient(new HttpClient(), new Uri(endpoint), "x"));

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public List<(HttpMethod Method, Uri? Uri, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri, body));
            return await answer(request, cancellationToken);
        }
    }
}
