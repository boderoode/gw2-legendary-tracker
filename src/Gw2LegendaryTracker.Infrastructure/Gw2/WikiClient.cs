using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Gw2;

namespace Gw2LegendaryTracker.Infrastructure.Gw2;

/// <summary>
/// Reads wikitext from the Guild Wars 2 Wiki's MediaWiki API (<c>api.php?action=parse</c>). The plain web pages refuse
/// automated requests; the API is meant for them. Requests go one at a time with a pause in between, carry a User-Agent
/// that names the app and where it lives, and never carry an API key or anything about the account.
/// </summary>
public sealed class WikiClient : IWikiClient, IDisposable
{
    public const string BaseAddress = "https://wiki.guildwars2.com/";

    /// <summary>Wikitext of a collection step's page is a few kilobytes; anything far larger is not what we asked for.</summary>
    public const int MaxResponseBytes = 2_000_000;

    private readonly HttpClient _http;
    private readonly string _userAgent;
    private readonly TimeSpan _pause;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _lastRequest = DateTimeOffset.MinValue;

    /// <param name="http">A client whose BaseAddress is <see cref="BaseAddress"/>.</param>
    /// <param name="appVersion">Shown in the User-Agent, so the wiki's administrators can see who asks.</param>
    /// <param name="pause">The least time between two requests; 400 ms when not given.</param>
    public WikiClient(HttpClient http, string appVersion, TimeSpan? pause = null, TimeProvider? time = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _userAgent = $"Gw2LegendaryTracker/{appVersion} (+https://github.com/boderoode/gw2-legendary-tracker)";
        _pause = pause ?? TimeSpan.FromMilliseconds(400);
        _time = time ?? TimeProvider.System;
    }

    public async Task<string?> GetWikitextAsync(string title, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var path = "api.php?action=parse&format=json&formatversion=2&prop=wikitext&redirects=1&page="
            + Uri.EscapeDataString(title.Trim());

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var wait = _lastRequest + _pause - _time.GetUtcNow();
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, _time, cancellationToken).ConfigureAwait(false);
            }

            try
            {
                return await SendAsync(path, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _lastRequest = _time.GetUtcNow();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<string?> SendAsync(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.UserAgent.ParseAdd(_userAgent);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new Gw2ApiException(Gw2ApiErrorKind.Offline, "Geen verbinding met de Guild Wars 2 Wiki. Controleer je internetverbinding.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new Gw2ApiException(Gw2ApiErrorKind.Offline, "De Guild Wars 2 Wiki reageert niet. Probeer het later opnieuw.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw response.StatusCode switch
                {
                    HttpStatusCode.TooManyRequests => new Gw2ApiException(Gw2ApiErrorKind.RateLimited, "De Guild Wars 2 Wiki vraagt om het rustiger aan te doen. Probeer het over een paar minuten opnieuw."),
                    >= HttpStatusCode.InternalServerError => new Gw2ApiException(Gw2ApiErrorKind.ServerError, "De Guild Wars 2 Wiki heeft een storing. Probeer het later opnieuw."),
                    _ => new Gw2ApiException(Gw2ApiErrorKind.Unexpected, string.Create(CultureInfo.InvariantCulture, $"De Guild Wars 2 Wiki weigerde het verzoek (HTTP {(int)response.StatusCode}).")),
                };
            }

            if (response.Content.Headers.ContentLength > MaxResponseBytes)
            {
                throw TooLarge();
            }

            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                using var limited = new MemoryStream();
                var buffer = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    if (limited.Length + read > MaxResponseBytes)
                    {
                        throw TooLarge();
                    }

                    limited.Write(buffer, 0, read);
                }

                return Wikitext(limited.ToArray());
            }
        }
    }

    /// <summary>The wikitext of a parse answer; <c>null</c> for a page that does not exist.</summary>
    internal static string? Wikitext(byte[] json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.TryGetProperty("error", out var error))
            {
                var code = error.TryGetProperty("code", out var c) ? c.GetString() : null;
                if (code is "missingtitle" or "invalidtitle")
                {
                    return null;
                }

                throw new Gw2ApiException(Gw2ApiErrorKind.Unexpected, $"De Guild Wars 2 Wiki gaf een fout: {code ?? "onbekend"}.");
            }

            if (root.TryGetProperty("parse", out var parse) && parse.TryGetProperty("wikitext", out var text))
            {
                // formatversion=2 gives a string; the older format an object with "*".
                return text.ValueKind switch
                {
                    JsonValueKind.String => text.GetString(),
                    JsonValueKind.Object when text.TryGetProperty("*", out var star) => star.GetString(),
                    _ => throw Unexpected(),
                };
            }

            throw Unexpected();
        }
        catch (JsonException ex)
        {
            throw new Gw2ApiException(Gw2ApiErrorKind.Unexpected, "De Guild Wars 2 Wiki gaf een onverwacht antwoord.", ex);
        }
    }

    private static Gw2ApiException Unexpected() => new(Gw2ApiErrorKind.Unexpected, "De Guild Wars 2 Wiki gaf een onverwacht antwoord.");

    private static Gw2ApiException TooLarge() => new(Gw2ApiErrorKind.Unexpected, "Het antwoord van de Guild Wars 2 Wiki was onverwacht groot en is niet gelezen.");
}
