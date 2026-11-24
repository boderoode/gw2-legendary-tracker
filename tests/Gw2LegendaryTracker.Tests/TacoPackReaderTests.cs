using System.IO.Compression;
using System.Text;
using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Infrastructure.Markers;

namespace Gw2LegendaryTracker.Tests;

public sealed class TacoPackReaderTests
{
    private static MemoryStream Pack(params (string Name, string Content)[] files)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), Encoding.UTF8);
                writer.Write(content);
            }
        }

        stream.Position = 0;
        return stream;
    }

    private const string Categories = """
        <OverlayData>
          <MarkerCategory name="collections" achievementId="999">
            <MarkerCategory name="testcollectie_i" achievementid="2571">
              <MarkerCategory name="oude_steen" achievementBit="3" />
              <MarkerCategory name="grot" ACHIEVEMENTBIT="4" />
            </MarkerCategory>
            <MarkerCategory name="zonder_bit" />
          </MarkerCategory>
          <MarkerCategory name="other" />
        </OverlayData>
        """;

    [Fact]
    public void Markers_get_their_step_from_their_category_tree_or_their_own_attributes()
    {
        using var stream = Pack(
            ("_markerCategories.xml", Categories),
            ("maps/26.xml", """
                <OverlayData><POIs>
                  <POI MapID="26" xpos="-180.5" ypos="18.25" zpos="323.75" type="collections.testcollectie_i.oude_steen" />
                  <POI MapID="26" xpos="1" ypos="2" zpos="3" type="Collections.TestCollectie_I.Grot.Inside" />
                  <POI MapID="50" xpos="4" ypos="5" zpos="6" type="other" achievementId="2447" achievementBit="0" />
                  <POI MapID="26" xpos="7" ypos="8" zpos="9" type="collections.zonder_bit" />
                  <POI MapID="26" xpos="7" ypos="8" zpos="9" type="other" />
                  <POI MapID="0" xpos="7" ypos="8" zpos="9" type="collections.testcollectie_i.oude_steen" />
                  <POI MapID="26" xpos="NaN" ypos="8" zpos="9" type="collections.testcollectie_i.oude_steen" />
                  <Trail trailData="x.trl" type="collections.testcollectie_i.oude_steen" />
                </POIs></OverlayData>
                """),
            ("Data/icon.png", "not xml"));

        var result = TacoPackReader.Read(stream, "Testpack");

        Assert.Equal("Testpack", result.Pack);
        Assert.Equal(0, result.SkippedFiles);
        Assert.Equal(
            [
                new PackMarker("Testpack", 2571, 3, 26, -180.5, 18.25, 323.75),
                new PackMarker("Testpack", 2571, 4, 26, 1, 2, 3),
                new PackMarker("Testpack", 2447, 0, 50, 4, 5, 6),
            ],
            result.Markers);
    }

    [Fact]
    public void A_file_with_a_dtd_or_broken_xml_is_skipped_and_the_rest_is_used()
    {
        using var stream = Pack(
            ("_markerCategories.xml", Categories),
            ("evil.xml", """<?xml version="1.0"?><!DOCTYPE x [<!ENTITY a "aaaa">]><OverlayData>&a;</OverlayData>"""),
            ("broken.xml", "<OverlayData><POI"),
            ("good.xml", """<OverlayData><POIs><POI MapID="26" xpos="1" ypos="2" zpos="3" type="collections.testcollectie_i.oude_steen" /></POIs></OverlayData>"""));

        var result = TacoPackReader.Read(stream, "Testpack");

        Assert.Equal(2, result.SkippedFiles);
        Assert.Single(result.Markers);
    }

    [Fact]
    public void Something_that_is_not_a_zip_is_refused_with_a_clear_message()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("dit is geen zip"));

        var error = Assert.Throws<InvalidDataException>(() => TacoPackReader.Read(stream, "X"));

        Assert.Contains("geen geldig marker pack", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_compression_bomb_is_refused()
    {
        using var stream = Pack(("bomb.xml", "<OverlayData>" + new string(' ', 20 * 1024 * 1024) + "</OverlayData>"));

        var error = Assert.Throws<InvalidDataException>(() => TacoPackReader.Read(stream, "X"));

        Assert.Contains("verdacht groot", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_pack_gives_no_markers() =>
        Assert.Empty(TacoPackReader.Read(Pack(), "Leeg").Markers);
}
