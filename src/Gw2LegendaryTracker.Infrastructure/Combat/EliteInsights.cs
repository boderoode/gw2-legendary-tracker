using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

/// <summary>Optional local parser. The only executable accepted is from the pinned release archive.</summary>
public static class EliteInsights
{
    internal const string Version = "v3.34.0.0";
    private const string Digest = "14A54D5630C5F8F6714C9097276AFBA88AB84CCA6CBC461E5764F5204342110C";
    private const string Release = "https://github.com/baaron4/GW2-Elite-Insights-Parser/releases/download/" + Version + "/GW2EICLI.zip";
    private const string Config = """
        SaveAtOut=true
        SaveOutHTML=false
        SaveOutJSON=true
        SaveOutCSV=false
        SaveOutTrace=false
        ParsePhases=true
        ComputeBuff=true
        ComputeCast=true
        ComputeDamage=true
        ComputeMechanics=true
        RawTimelineArrays=true
        ParseCombatReplay=false
        UploadToDPSReports=false
        UploadToWingman=false
        UploadToRaidar=false
        SendEmbedToWebhook=false
        SendSimpleMessageToWebhook=false
        AutoDiscordBatch=false
        CompressRaw=false
        SkipFailedTries=false
        SingleThreaded=true
        """;

    private static void Check(byte[] zip)
    {
        if (Convert.ToHexString(SHA256.HashData(zip)) != Digest)
            throw new InvalidDataException("Elite Insights checksum mismatch. Disable and re-enable full logs.");
    }

    internal static async Task InstallAsync(string path, CancellationToken token)
    {
        using var client = new HttpClient(new HttpClientHandler { UseCookies = false })
        {
            MaxResponseContentBufferSize = 8 * 1024 * 1024,
            Timeout = TimeSpan.FromSeconds(60)
        };
        var zip = await client.GetByteArrayAsync(new Uri(Release), token).ConfigureAwait(false);
        Check(zip);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllBytesAsync(temp, zip, token).ConfigureAwait(false);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    internal static byte[] Parse(string path, byte[] raw, int limit, CancellationToken token)
    {
        if (new FileInfo(path).Length != 4165274) throw new InvalidDataException("Unexpected Elite Insights package.");
        var zip = File.ReadAllBytes(path);
        Check(zip);
        var work = Directory.CreateTempSubdirectory("TyriaEI-");
        try
        {
            using var stream = new MemoryStream(zip);
            ZipFile.ExtractToDirectory(stream, work.FullName);
            var input = Path.Combine(work.FullName, "fight.evtc");
            var config = Path.Combine(work.FullName, "local.conf");
            File.WriteAllBytes(input, raw);
            File.WriteAllText(config, Config);
            var start = new ProcessStartInfo(Path.Combine(work.FullName, "GuildWars2EliteInsights-CLI.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = work.FullName,
                ArgumentList = { "-c", config, input }
            };
            start.Environment["DOTNET_DISABLE_GUI_ERRORS"] = "1";
            token.ThrowIfCancellationRequested();
            using var process = Process.Start(start) ?? throw new IOException("Cannot start Elite Insights.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            try { process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                process.WaitForExit();
                token.ThrowIfCancellationRequested();
                throw new IOException("Elite Insights timed out.");
            }
            var reports = work.GetFiles("fight_*.json");
            if (process.ExitCode != 0 || reports.Length != 1 || reports[0].Length > limit)
                throw new InvalidDataException("Elite Insights could not parse this log. Check .NET 10 or disable full logs for basic import.");
            return File.ReadAllBytes(reports[0].FullName);
        }
        catch (System.ComponentModel.Win32Exception ex) { throw new IOException("Elite Insights could not run.", ex); }
        finally { work.Delete(recursive: true); }
    }
}
