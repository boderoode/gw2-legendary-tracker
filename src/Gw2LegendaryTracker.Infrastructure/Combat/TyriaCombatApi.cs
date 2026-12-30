using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

public sealed record LiveCombat(string Source, string Status, DamageReading? Reading, bool Incomplete);

/// <summary>Session-only, read-only API. No browser access or external listening sockets.</summary>
public sealed class TyriaCombatApi : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly CombatArchive _archive;
    private readonly Func<LiveCombat> _live;
    private readonly byte[] _credential;
    public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public string Address => _app.Urls.Single();

    public TyriaCombatApi(CombatArchive archive, Func<LiveCombat> live)
    {
        _archive = archive;
        _live = live;
        _credential = Encoding.UTF8.GetBytes("Bearer " + Token);
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseSockets().UseKestrelCore().ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, 0);
            options.Limits.MaxConcurrentConnections = 8;
            options.Limits.MaxRequestBodySize = 0;
            options.AddServerHeader = false;
        });
        builder.Services.AddRouting();
        _app = builder.Build();
        _app.Run(HandleAsync);
    }

    public Task StartAsync(CancellationToken token = default) => _app.StartAsync(token);

    private async Task HandleAsync(HttpContext context)
    {
        var request = context.Request;
        var response = context.Response;
        response.Headers.CacheControl = "no-store";
        if (!HttpMethods.IsGet(request.Method) || request.Host.Host != "127.0.0.1" ||
            request.Headers.ContainsKey("Origin") || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(request.Headers.Authorization.ToString()), _credential))
        {
            response.StatusCode = 403;
            return;
        }

        try
        {
            var result = Resolve(request);
            if (result is null) { response.StatusCode = 404; return; }
            await response.WriteAsJsonAsync(result, context.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            if (!response.HasStarted) response.StatusCode = 404;
        }
    }

    private object? Resolve(HttpRequest request)
    {
        var path = request.Path.Value?.TrimEnd('/') ?? "";
        if (path == "/combat/live") return _live();
        if (path == "/combat/history") return _archive.ListReports();
        var parts = path.Split('/');
        if (parts.Length is < 3 or > 4 || parts[1] != "combat") return null;
        var id = parts[2];
        var report = _archive.Load(id);
        int Index(string key, int fallback) => !request.Query.ContainsKey(key) ? fallback :
            int.TryParse(request.Query[key], out var n) ? n : -1;
        var p = Index("player", report.Recorder);
        var f = Index("phase", 0);
        var t = Index("target", 0);
        if (p < 0 || p >= report.Players.Count || f < 0 || f >= report.Phases.Count || t < 0 || t >= report.Targets.Count) return null;
        var sample = report.Measurements(p, f, t);
        var totals = new { sample.Dps, sample.Damage, sample.Taken };
        var section = parts.Length == 4 ? parts[3] : "overview";
        object? data;
        if (section == "overview")
        {
            data = new { report.Name, report.Date, report.Outcome, report.Players, report.Phases, report.Targets, totals };
        }
        else if (section == "compare")
        {
            if (t != 0 || !request.Query.TryGetValue("reference", out var referenceId)) return null;
            var reference = _archive.Load(referenceId.ToString());
            var other = Index("referencePlayer", reference.Recorder);
            var otherPhase = Index("referencePhase", 0);
            if (other < 0 || other >= reference.Players.Count || otherPhase < 0 || otherPhase >= reference.Phases.Count) return null;
            data = report.Compare(p, f, reference, other, otherPhase);
        }
        else if (section is "rotation" or "timeline")
        {
            var series = section == "rotation" ? sample.Rotation : sample.Timeline;
            data = series.ValueKind == JsonValueKind.Array ? series : null;
        }
        else
        {
            var a = report.Analyze(p, f, t);
            data = section switch
            {
                "damage" => a.Skills,
                "boons" => a.Boons,
                "incoming" => a.Incoming,
                "mechanics" => a.Mechanics,
                "opportunities" => a.Opportunities,
                "avoidable" => Marked(id, p, f, a),
                _ => null,
            };
            if (data is null) return null;
        }

        return new { id, report.Source, player = p, phase = f, target = t, data };
    }

    private object Marked(string id, int p, int f, FightAnalysis analysis)
    {
        var marks = _archive.Marks(id);
        var rows = analysis.Incoming.Where(row => marks.Contains($"{p}-{f}-{row.Key}")).ToArray();
        return new { manual = true, damage = rows.Sum(row => row.Value), rows };
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync().ConfigureAwait(false);
        await _app.DisposeAsync().ConfigureAwait(false);
    }
}
