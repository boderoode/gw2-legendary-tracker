using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Numerics;
using Gw2LegendaryTracker.Core.Collections;

namespace Gw2LegendaryTracker.Infrastructure.Markers;

/// <summary>What was read from a marker pack.</summary>
/// <param name="SkippedFiles">XML files that could not be read (broken, or with a DTD); the rest of the pack is used.</param>
public sealed record TacoPackResult(string Pack, IReadOnlyList<PackMarker> Markers, int SkippedFiles);

/// <summary>
/// Reads the markers of a TacO/Blish marker pack (<c>.taco</c>: a zip with XML files) that belong to an achievement
/// step: a <c>POI</c> whose own attributes or whose category (<c>MarkerCategory</c>, inherited down the tree) give an
/// <c>achievementId</c> and an <c>achievementBit</c>. Tagged trails supply a starting point and a path.
/// The pack is untrusted input: sizes are limited, compression bombs are refused, and XML is read without DTDs.
/// </summary>
public static class TacoPackReader
{
    public const long MaxPackBytes = 300L * 1024 * 1024;
    public const int MaxEntries = 100_000;
    public const long MaxXmlBytes = 64L * 1024 * 1024;
    public const long MaxTotalXmlBytes = 1024L * 1024 * 1024;

    /// <summary>XML compresses well, but not this well: a larger ratio on a big entry is treated as a zip bomb.</summary>
    public const int MaxCompressionRatio = 200;

    public static TacoPackResult Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var info = new FileInfo(path);
        if (info.Length > MaxPackBytes)
        {
            throw new InvalidDataException($"Het marker pack is groter dan {MaxPackBytes / 1024 / 1024} MB en is niet ingelezen.");
        }

        using var stream = info.OpenRead();
        return Read(stream, Path.GetFileNameWithoutExtension(path));
    }

    public static TacoPackResult Read(Stream stream, string packName)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrWhiteSpace(packName);

        ZipArchive zip;
        try
        {
            zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("Dit is geen geldig marker pack (geen zip-bestand).", ex);
        }

        using (zip)
        {
            var xmlEntries = Check(zip);
            var categories = new Dictionary<string, (int? Id, int? Bit)>(StringComparer.OrdinalIgnoreCase);
            var skipped = 0;

            // Categories first (they may be defined in any file), then the markers that use them.
            foreach (var entry in xmlEntries)
            {
                if (!TryRead(entry, reader => ReadCategories(reader, categories)))
                {
                    skipped++;
                }
            }

            var trails = zip.Entries.Where(e => e.FullName.EndsWith(".trl", StringComparison.OrdinalIgnoreCase))
                .GroupBy(e => Normalize(e.FullName), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var markers = new List<PackMarker>();
            var remainingBytes = 16 * 1024 * 1024;
            foreach (var entry in xmlEntries)
            {
                TryRead(entry, reader => ReadMarkers(reader, categories, packName, markers, trails, ref remainingBytes));
            }

            return new TacoPackResult(packName, [.. markers.OrderByDescending(m => m.Trail is not null)], skipped);
        }
    }

    private static List<ZipArchiveEntry> Check(ZipArchive zip)
    {
        if (zip.Entries.Count > MaxEntries)
        {
            throw new InvalidDataException("Het marker pack bevat te veel bestanden en is niet ingelezen.");
        }

        var xml = zip.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
        long total = 0;
        foreach (var entry in xml)
        {
            if (entry.Length > MaxXmlBytes
                || (entry.Length > 1024 * 1024 && entry.CompressedLength > 0 && entry.Length / entry.CompressedLength > MaxCompressionRatio))
            {
                throw new InvalidDataException($"Het marker pack bevat een verdacht groot bestand ({entry.FullName}) en is niet ingelezen.");
            }

            total += entry.Length;
            if (total > MaxTotalXmlBytes)
            {
                throw new InvalidDataException("Het marker pack is uitgepakt te groot en is niet ingelezen.");
            }
        }

        return xml;
    }

    private static bool TryRead(ZipArchiveEntry entry, Action<XmlReader> read)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = true,
            MaxCharactersInDocument = MaxXmlBytes,
        };

        try
        {
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, settings);
            read(reader);
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static void ReadCategories(XmlReader reader, Dictionary<string, (int? Id, int? Bit)> categories)
    {
        var path = new List<string>();
        var inherited = new List<(int? Id, int? Bit)>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && Is(reader, "MarkerCategory") && path.Count > 0)
            {
                path.RemoveAt(path.Count - 1);
                inherited.RemoveAt(inherited.Count - 1);
                continue;
            }

            if (reader.NodeType != XmlNodeType.Element || !Is(reader, "MarkerCategory"))
            {
                continue;
            }

            var name = Attribute(reader, "name");
            var parent = inherited.Count > 0 ? inherited[^1] : (null, null);
            var own = (Id: IntAttribute(reader, "achievementId") ?? parent.Id, Bit: IntAttribute(reader, "achievementBit") ?? parent.Bit);
            var isEmpty = reader.IsEmptyElement;
            if (!string.IsNullOrWhiteSpace(name))
            {
                categories[string.Join('.', path.Append(name.Trim()))] = own;
            }

            // Every opened category is closed again by its end element, also one without a usable name.
            if (!isEmpty)
            {
                path.Add(string.IsNullOrWhiteSpace(name) ? "?" : name.Trim());
                inherited.Add(own);
            }
        }
    }

    private static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/');

    private static PackMarker? ReadTrail(ZipArchiveEntry entry, string pack, int id, int bit, ref int remaining)
    {
        if (entry.Length is < 32 or > 240008 || entry.Length > remaining || (entry.Length - 8) % 12 != 0) return null;
        remaining -= (int)entry.Length;
        using var reader = new BinaryReader(entry.Open());
        if (reader.ReadInt32() != 0) return null;
        var mapId = reader.ReadInt32();
        if (mapId <= 0) return null;
        var points = new Vector3[(entry.Length - 8) / 12];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            if (!float.IsFinite(points[i].LengthSquared())) return null;
        }
        var start = points.FirstOrDefault(p => p != Vector3.Zero);
        return start == Vector3.Zero ? null : new PackMarker(pack, id, bit, mapId, start.X, start.Y, start.Z) { Trail = points };
    }

    private static void ReadMarkers(XmlReader reader, Dictionary<string, (int? Id, int? Bit)> categories, string pack,
        List<PackMarker> markers, Dictionary<string, ZipArchiveEntry> trails, ref int remaining)
    {
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || (!Is(reader, "POI") && !Is(reader, "Trail")))
            {
                continue;
            }

            var category = Attribute(reader, "type") is { } type ? Category(categories, type.Trim()) : (null, null);
            var id = IntAttribute(reader, "achievementId") ?? category.Id;
            var bit = IntAttribute(reader, "achievementBit") ?? category.Bit;
            if (id is > 0 && bit is null && ReturnIds.Contains(id.Value)) bit = 0;
            if (Is(reader, "Trail"))
            {
                if (id is > 0 && bit is >= 0 && Attribute(reader, "trailData") is { } path &&
                    trails.TryGetValue(Normalize(path), out var entry) &&
                    ReadTrail(entry, pack, id.Value, bit.Value, ref remaining) is { } marker)
                {
                    markers.Add(marker);
                }
                continue;
            }
            var map = IntAttribute(reader, "MapID");
            var x = DoubleAttribute(reader, "xpos");
            var y = DoubleAttribute(reader, "ypos");
            var z = DoubleAttribute(reader, "zpos");
            if (id is > 0 && bit is >= 0 && map is > 0 && x is { } px && y is { } py && z is { } pz)
            {
                markers.Add(new PackMarker(pack, id.Value, bit.Value, map.Value, px, py, pz));
            }
        }
    }

    /// <summary>The category of a marker; when not defined itself, the nearest defined parent ("a.b.c", then "a.b", then "a").</summary>
    private static (int? Id, int? Bit) Category(Dictionary<string, (int? Id, int? Bit)> categories, string type)
    {
        for (var key = type; key.Length > 0; key = key.LastIndexOf('.') is var dot and > 0 ? key[..dot] : string.Empty)
        {
            if (categories.TryGetValue(key, out var found))
            {
                return found;
            }
        }

        return (null, null);
    }

    private static readonly HashSet<int> ReturnIds = ReturnJourney.Groups.SelectMany(g => g.Parts).Select(p => p.AchievementId).ToHashSet();

    private static bool Is(XmlReader reader, string name) => string.Equals(reader.LocalName, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Attribute names differ in case between packs (achievementId, achievementid); match them all.</summary>
    private static string? Attribute(XmlReader reader, string name)
    {
        if (!reader.HasAttributes)
        {
            return null;
        }

        for (var i = 0; i < reader.AttributeCount; i++)
        {
            reader.MoveToAttribute(i);
            if (string.Equals(reader.LocalName, name, StringComparison.OrdinalIgnoreCase))
            {
                var value = reader.Value;
                reader.MoveToElement();
                return value;
            }
        }

        reader.MoveToElement();
        return null;
    }

    private static int? IntAttribute(XmlReader reader, string name) =>
        int.TryParse(Attribute(reader, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static double? DoubleAttribute(XmlReader reader, string name) =>
        double.TryParse(Attribute(reader, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;
}
