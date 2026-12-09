using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ithaca.Application.Email;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ithaca.Infrastructure.Email;

/// <summary>
/// <see cref="IEmailSender"/> on Resend's HTTP API (<c>POST /emails</c>, L4). The key is a sending-only key from
/// <see cref="EmailOptions.ApiKey"/>. Failures are logged by status or exception type only in Production (in Development,
/// Resend's error <c>name</c> and <c>message</c> are included to diagnose unverified domains or bad keys); never the
/// recipient address or email content.
/// </summary>
internal sealed partial class ResendEmailSender(
    HttpClient http,
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    ILogger<ResendEmailSender> logger) : IEmailSender
{
    public async Task<bool> SendAsync(EmailMessage message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var request = new HttpRequestMessage(HttpMethod.Post, "emails")
        {
            Content = JsonContent.Create(new ResendEmail(options.Value.From, [message.To], message.Subject, message.Html, message.Text)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.ApiKey);

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            if (environment.IsDevelopment() && await ReadErrorAsync(response, ct) is { } detail)
            {
                LogRefusedWithDetail(logger, (int)response.StatusCode, detail.Name ?? "error", detail.Message ?? "");
            }
            else
            {
                LogRefused(logger, (int)response.StatusCode);
            }

            return false;
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            LogUnreachable(logger, e.GetType().Name);
            return false;
        }
    }

    private static async Task<ResendError?> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync<ResendError>(ct);
            return error is not null && (!string.IsNullOrWhiteSpace(error.Name) || !string.IsNullOrWhiteSpace(error.Message))
                ? error
                : null;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or HttpRequestException)
        {
            return null;
        }
    }

    private sealed record ResendEmail(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] string[] To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("html")] string Html,
        [property: JsonPropertyName("text")] string Text);

    private sealed record ResendError(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("message")] string? Message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Resend refused an email with status {Status}")]
    private static partial void LogRefused(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Resend refused an email with status {Status} ({ErrorName}: {ErrorMessage})")]
    private static partial void LogRefusedWithDetail(ILogger logger, int status, string errorName, string errorMessage);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Resend could not be reached ({Error})")]
    private static partial void LogUnreachable(ILogger logger, string error);
}
