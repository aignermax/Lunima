using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace CAP_Core.Feedback.Relay;

/// <summary>
/// Sends reports to the feedback relay over HTTPS. The app holds no GitHub credentials: the relay
/// owns them and files the issue. Every failure becomes a <see cref="FeedbackSendResult"/>, never
/// an exception, so the caller keeps the report and can retry or fall back to a GitHub draft.
/// </summary>
public sealed class FeedbackRelayClient : IFeedbackTransport
{
    /// <summary>How long one send may take before it counts as a timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(45);

    private readonly HttpClient _http;
    private readonly Uri _endpoint;
    private readonly string _client;
    private readonly TimeSpan _timeout;

    /// <summary>Creates the client for the relay at <paramref name="endpoint"/>.</summary>
    /// <param name="http">HTTP client; tests pass one with a fake handler.</param>
    /// <param name="endpoint">Absolute HTTPS URL of the relay's report endpoint.</param>
    /// <param name="client">Sending app and version, e.g. <c>Lunima 0.27.0</c>.</param>
    /// <param name="timeout">Send timeout; <see cref="DefaultTimeout"/> when null.</param>
    public FeedbackRelayClient(HttpClient http, Uri endpoint, string client, TimeSpan? timeout = null)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("The feedback relay must be an absolute https URL.", nameof(endpoint));
        (_http, _endpoint, _client, _timeout) = (http, endpoint, client, timeout ?? DefaultTimeout);
    }

    /// <inheritdoc/>
    public async Task<FeedbackSendResult> SendAsync(FeedbackPayload payload, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);
        try
        {
            var request = FeedbackRelayContract.ToRequest(payload, _client);
            using var response = await _http.PostAsJsonAsync(_endpoint, request, FeedbackRelayContract.Json, deadline.Token)
                .ConfigureAwait(false);
            return await Interpret(response, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return FeedbackSendResult.Failed(FeedbackFailure.Cancelled);
        }
        catch (OperationCanceledException)
        {
            return FeedbackSendResult.Failed(FeedbackFailure.Timeout, $"No answer within {_timeout.TotalSeconds:0} s.");
        }
        catch (HttpRequestException error)
        {
            return FeedbackSendResult.Failed(FeedbackFailure.Network, error.Message);
        }
    }

    private static async Task<FeedbackSendResult> Interpret(HttpResponseMessage response, CancellationToken token)
    {
        var answer = await ReadAnswer(response, token).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            return answer?.IssueUrl is { } url && Uri.TryCreate(url, UriKind.Absolute, out var issue) && issue.Scheme == Uri.UriSchemeHttps
                ? new FeedbackSendResult(FeedbackSendStatus.Created, url)
                : FeedbackSendResult.Failed(FeedbackFailure.Server, "The relay answered without an issue link.");
        }
        var detail = answer?.Message ?? answer?.Error ?? $"HTTP {(int)response.StatusCode}";
        return FeedbackSendResult.Failed(Classify(response.StatusCode), detail);
    }

    private static FeedbackFailure Classify(HttpStatusCode status) => status switch
    {
        HttpStatusCode.RequestEntityTooLarge => FeedbackFailure.TooLarge,
        HttpStatusCode.TooManyRequests => FeedbackFailure.RateLimited,
        >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError => FeedbackFailure.Rejected,
        _ => FeedbackFailure.Server,
    };

    private static async Task<FeedbackRelayResponse?> ReadAnswer(HttpResponseMessage response, CancellationToken token)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<FeedbackRelayResponse>(FeedbackRelayContract.Json, token)
                .ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
