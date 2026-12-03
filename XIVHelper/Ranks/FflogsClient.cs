using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace XIVHelper.Ranks;

/// <summary>A refusal or a failure, worded for the player.</summary>
public sealed class FflogsException : Exception
{
    public FflogsException(string message) : base(message)
    {
    }
}

/// <summary>Sends questions to FF Logs' API with the player's key; the token it is given lives in memory only.</summary>
public sealed class FflogsClient : IDisposable
{
    public const string Agent = "XIVHelper";
    public const int TimeoutSeconds = 40;

    private readonly record struct Answer(HttpStatusCode Status, string Body, bool Challenge, int? RetrySeconds);

    private readonly HttpClient http;
    private (FflogsKey Key, string Token, DateTime Until)? held;

    public FflogsClient(HttpMessageHandler handler, TimeSpan? timeout = null)
    {
        http = new HttpClient(handler) { Timeout = timeout ?? TimeSpan.FromSeconds(TimeoutSeconds), MaxResponseContentBufferSize = 16 * 1024 * 1024 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(Agent);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public void Dispose() => http.Dispose();

    /// <summary>The answer to one question, as text.</summary>
    public async Task<string> Ask(FflogsKey key, string query, DateTime now, CancellationToken stop)
    {
        for (var attempt = 1; ; attempt++)
        {
            var token = await Token(key, now, stop).ConfigureAwait(false);
            using var request = new HttpRequestMessage(HttpMethod.Post, Fflogs.ApiAddress);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Content = new StringContent(JsonSerializer.Serialize(new Dictionary<string, string> { ["query"] = query }), Encoding.UTF8, "application/json");
            var answer = await Send(request, stop).ConfigureAwait(false);
            if (answer.Status == HttpStatusCode.OK) return answer.Body;
            // a token it does not know is answered 404 (seen 2026-12-03); a new one is worth one try
            if (answer.Status is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound && attempt == 1)
            {
                held = null;
                continue;
            }
            throw new FflogsException(Refusal(answer, now));
        }
    }

    private async Task<string> Token(FflogsKey key, DateTime now, CancellationToken stop)
    {
        if (held is { } have && have.Key == key && now < have.Until) return have.Token;
        held = null;
        using var request = new HttpRequestMessage(HttpMethod.Post, Fflogs.TokenAddress);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{key.Id}:{key.Secret}")));
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials" });
        var answer = await Send(request, stop).ConfigureAwait(false);
        if (answer.Status is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest)
            throw new FflogsException($"FF Logs did not accept the key in {Fflogs.KeyFile} ({Said(answer.Body, "error") ?? $"HTTP {(int)answer.Status}"})");
        if (answer.Status != HttpStatusCode.OK) throw new FflogsException(Refusal(answer, now));
        var token = Said(answer.Body, "access_token");
        if (string.IsNullOrEmpty(token)) throw new FflogsException("FF Logs accepted the key and gave no token");
        // asked for anew well before it runs out
        var seconds = Seconds(answer.Body);
        held = (key, token, now + TimeSpan.FromSeconds(Math.Max(60, seconds - 3600)));
        return token;
    }

    private async Task<Answer> Send(HttpRequestMessage request, CancellationToken stop)
    {
        try
        {
            using var response = await http.SendAsync(request, stop).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(stop).ConfigureAwait(false);
            var challenge = response.Headers.TryGetValues("cf-mitigated", out var values) && values.Any(value => value.Contains("challenge", StringComparison.OrdinalIgnoreCase));
            int? retry = response.Headers.RetryAfter?.Delta is { } wait ? (int)wait.TotalSeconds : null;
            // the check's own page, where the header is missing
            var page = response.StatusCode != HttpStatusCode.OK && body.Contains("Just a moment...", StringComparison.Ordinal);
            return new Answer(response.StatusCode, body, challenge || page, retry);
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            throw new FflogsException($"FF Logs did not answer within {Math.Ceiling(http.Timeout.TotalSeconds):0} seconds");
        }
        catch (HttpRequestException ex)
        {
            throw new FflogsException($"FF Logs could not be reached ({Fflogs.Clip(ex.InnerException?.Message ?? ex.Message)})");
        }
    }

    private static string Refusal(Answer answer, DateTime now)
    {
        if (answer.Challenge) return "FF Logs answered with a check for a human, which this plugin does not answer";
        if (answer.Status == HttpStatusCode.TooManyRequests)
            return "FF Logs says this key's hourly allowance is used up" + (answer.RetrySeconds is { } seconds ? $"; it is whole again at {Fflogs.Again(seconds, now)}" : "");
        var said = Fflogs.Clip(Said(answer.Body, "message") ?? Said(answer.Body, "error"));
        return $"FF Logs answered HTTP {(int)answer.Status}" + (said.Length == 0 ? "" : $" ({said})");
    }

    private static string? Said(string body, string name)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static double Seconds(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("expires_in", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var seconds) ? seconds : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }
}
