using System.Text.Json;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

public sealed class CombatInbox(CombatArchive archive, string directory, bool remember = false)
{
    private readonly string _archivePrefix = Path.TrimEndingDirectorySeparator(archive.DirectoryPath) + Path.DirectorySeparatorChar;
    private readonly string _ledger = Path.Combine(archive.DirectoryPath, "watch.imports");
    private HashSet<string>? _completed;

    private static string Fingerprint(FileInfo file, bool full)
    {
        var source = FormattableString.Invariant($"{file.FullName}\n{file.LastWriteTimeUtc.Ticks}\n{file.Length}\n{(full ? EliteInsights.Version : "basic")}");
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(source)));
    }

    private readonly Dictionary<string, (DateTime Modified, long Size, bool Failed, bool Full)> _seen = new(StringComparer.OrdinalIgnoreCase);

    public (int Imported, int Failed) Scan() => Scan(CancellationToken.None);

    public (int Imported, int Failed) Scan(CancellationToken token)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden };
        var count = 0;
        var attempts = 0;
        if (remember) _completed ??= File.Exists(_ledger) ? new(File.ReadLines(_ledger), StringComparer.Ordinal) : [];
        var fullLogs = archive.FullLogs;
        var cutoff = DateTime.UtcNow.AddSeconds(-3);
        var pending = new List<FileInfo>();
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", options))
        {
            token.ThrowIfCancellationRequested();
            if (file.FullName.StartsWith(_archivePrefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (file.Extension.ToLowerInvariant() is not (".json" or ".evtc" or ".zevtc") &&
                !file.Name.EndsWith(".evtc.zip", StringComparison.OrdinalIgnoreCase)) continue;
            if (file.LastWriteTimeUtc > cutoff) continue;
            var full = fullLogs && !file.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase);
            if (_seen.TryGetValue(file.FullName, out var old) && old.Modified == file.LastWriteTimeUtc && old.Size == file.Length && full == old.Full) continue;
            pending.Add(file);
        }
        foreach (var file in pending.OrderByDescending(item => item.LastWriteTimeUtc))
        {
            token.ThrowIfCancellationRequested();
            var full = fullLogs && !file.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase);
            var fingerprint = remember ? Fingerprint(file, full) : "";
            if (_completed?.Contains(fingerprint) == true)
            {
                _seen[file.FullName] = (file.LastWriteTimeUtc, file.Length, false, full);
                continue;
            }
            if (attempts >= 10) break;
            try
            {
                archive.Import(file.FullName, token);
                attempts += full ? 10 : 1;
                if (_completed != null)
                {
                    File.AppendAllText(_ledger, fingerprint + Environment.NewLine);
                    _completed.Add(fingerprint);
                }
                count++;
                _seen[file.FullName] = (file.LastWriteTimeUtc, file.Length, false, full);
            }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
            {
                // ArcDPS can still hold a completed file open. Retry on the next scan.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                attempts += full ? 10 : 1;
                _seen[file.FullName] = (file.LastWriteTimeUtc, file.Length, true, full);
            }
        }

        return (count, _seen.Values.Count(v => v.Failed));
    }
}
