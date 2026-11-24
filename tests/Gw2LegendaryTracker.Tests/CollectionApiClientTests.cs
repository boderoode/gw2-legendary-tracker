using System.Diagnostics;
using System.Net;
using System.Text;
using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Gw2;
using Gw2LegendaryTracker.Infrastructure.Gw2;

namespace Gw2LegendaryTracker.Tests;

public sealed class CollectionApiClientTests
{
    private static Gw2ApiClient CreateClient(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://api.guildwars2.com/") });

    [Fact]
    public async Task Categories_accept_ids_as_numbers_and_as_objects()
    {
        var handler = new StubHandler(_ => StubHandler.Json("""
            [
              {"id":114,"name":"Legendary Weapons","achievements":[2571, {"id":2447,"flags":[]}, 2571, "x", -1]},
              {"id":2,"name":"","achievements":[1]},
              null
            ]
            """));

        var categories = await CreateClient(handler).GetAchievementCategoriesAsync();

        Assert.Equal("/v2/achievements/categories?ids=all&lang=en", Assert.Single(handler.Requests).RequestUri!.PathAndQuery);
        Assert.Equal(new AchievementCategory(114, "Legendary Weapons", [2571, 2447]), Assert.Single(categories));
    }

    [Fact]
    public async Task Achievements_number_their_bits_by_position_and_know_hidden_ones()
    {
        var handler = new StubHandler(_ => StubHandler.Json("""
            [
              {"id":2447,"name":"Testcollectie II","description":"Tweede deel.","flags":["Pvp","Hidden","RequiresUnlock"],
               "bits":[{"type":"Item","id":70001},{"type":"Text","text":"Praat met iemand"},{"type":"Minipet","id":5},{"type":"Item"}]},
              {"id":0,"name":"kapot"},
              {"id":2571,"name":"Testcollectie I","flags":[]}
            ]
            """));

        var achievements = await CreateClient(handler).GetAchievementsAsync([2447, 2571]);

        Assert.Null(Assert.Single(handler.Requests).Headers.Authorization);
        Assert.Equal(
            new CollectionDefinition(2447, "Testcollectie II", "Tweede deel.", true,
                [new(0, 70001, null), new(1, null, "Praat met iemand"), new(2, null, null), new(3, null, null)]),
            achievements[0]);
        Assert.False(achievements[1].IsHidden);
        Assert.Empty(achievements[1].Bits);
    }

    [Fact]
    public async Task Account_bits_are_read_with_the_key_in_the_header_only()
    {
        var handler = new StubHandler(_ => StubHandler.Json("""
            [{"id":2571,"current":3,"max":19,"done":false,"bits":[4,0,4,-2]},{"id":2447,"done":true}]
            """));

        var bits = await CreateClient(handler).GetAccountAchievementBitsAsync(TestData.Key, [2571, 2447]);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
        Assert.DoesNotContain(TestData.Key, request.RequestUri!.ToString(), StringComparison.Ordinal);
        Assert.Equal([new AccountAchievementBits(2571, false, [0, 4]), new AccountAchievementBits(2447, true, [])], bits);
    }

    [Fact]
    public async Task Account_bits_without_any_progress_are_an_empty_list()
    {
        var handler = new StubHandler(_ => StubHandler.Json("""{"text":"all ids provided are invalid"}""", HttpStatusCode.NotFound));

        Assert.Empty(await CreateClient(handler).GetAccountAchievementBitsAsync(TestData.Key, [1]));
    }

    [Fact]
    public async Task The_world_map_reads_maps_places_areas_and_hearts()
    {
        var handler = new StubHandler(_ => StubHandler.Json("""
            {"regions":{"1":{"name":"Shiverpeaks","maps":{
              "26":{"name":"Dredgehaunt Cliffs","map_rect":[[-30720,-36864],[30720,36864]],"continent_rect":[[51456,30208],[54016,33280]],
                    "points_of_interest":{"1":{"name":"Leaning Grade","type":"landmark","coord":[52657.7,32978.8],"chat_link":"[&BCoCAAA=]"},
                                          "2":{"name":"Some Waypoint","type":"waypoint","coord":[52000,31000],"chat_link":"[&BAEAAAA=]"},
                                          "3":{"type":"landmark","coord":[1,1]},
                                          "4":{"name":"Strange","type":"unknown","coord":[1,1]}},
                    "sectors":{"9":{"name":"Heimdahl's Last Stand","coord":[52803.3,33923.4]}},
                    "tasks":{"7":{"objective":"Help the dwarves.","coord":[52500,32000]}}},
              "0":{"name":"Broken","continent_rect":[[5,5],[1,1]]},
              "x":{"name":"Not a number","continent_rect":[[1,1],[5,5]]}
            }}}}
            """));

        var world = await CreateClient(handler).GetWorldMapAsync();

        Assert.Equal("/v2/continents/1/floors/1?lang=en", Assert.Single(handler.Requests).RequestUri!.PathAndQuery);
        var map = Assert.Single(world.Maps);
        Assert.Equal(new MapArea(26, "Dredgehaunt Cliffs", 51456, 30208, 54016, 33280, new MapRect(-30720, -36864, 30720, 36864)), map);
        Assert.Equal(
            ["Leaning Grade:Landmark", "Some Waypoint:Waypoint", "Heimdahl's Last Stand:Sector", "Help the dwarves:Heart"],
            world.Places.Select(p => $"{p.Name}:{p.Kind}"));
        Assert.Equal("[&BCoCAAA=]", world.PlacesNamed("leaning grade", 26).First().ChatLink);
    }

    [Fact]
    public async Task An_empty_world_map_is_an_error_rather_than_a_world_without_places()
    {
        var handler = new StubHandler(_ => StubHandler.Json("""{"regions":{}}"""));

        var error = await Assert.ThrowsAsync<Gw2ApiException>(() => CreateClient(handler).GetWorldMapAsync());

        Assert.Equal(Gw2ApiErrorKind.Unexpected, error.Kind);
    }
}

public sealed class WikiClientTests
{
    private static WikiClient Create(HttpMessageHandler handler, TimeSpan? pause = null) =>
        new(new HttpClient(handler) { BaseAddress = new Uri(WikiClient.BaseAddress) }, "9.9.9", pause ?? TimeSpan.Zero);

    [Fact]
    public async Task A_page_is_asked_through_the_api_with_an_honest_user_agent_and_no_key()
    {
        var handler = new StubHandler(_ => StubHandler.Json("""{"parse":{"title":"Oude Steen","pageid":1,"wikitext":"{{Item infobox}}"}}"""));
        using var wiki = Create(handler);

        var text = await wiki.GetWikitextAsync("Oude Steen (trophy)");

        Assert.Equal("{{Item infobox}}", text);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(
            "/api.php?action=parse&format=json&formatversion=2&prop=wikitext&redirects=1&page=Oude%20Steen%20%28trophy%29",
            request.RequestUri!.PathAndQuery);
        Assert.Contains("Gw2LegendaryTracker/9.9.9", request.Headers.UserAgent.ToString(), StringComparison.Ordinal);
        Assert.Null(request.Headers.Authorization);
    }

    [Fact]
    public async Task A_missing_page_is_null_and_other_errors_are_reported()
    {
        using var missing = Create(new StubHandler(_ => StubHandler.Json("""{"error":{"code":"missingtitle","info":"The page you specified doesn't exist."}}""")));
        using var broken = Create(new StubHandler(_ => StubHandler.Json("""{"error":{"code":"internal_api_error"}}""")));

        Assert.Null(await missing.GetWikitextAsync("Bestaat niet"));
        var error = await Assert.ThrowsAsync<Gw2ApiException>(() => broken.GetWikitextAsync("X"));
        Assert.Contains("internal_api_error", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, Gw2ApiErrorKind.RateLimited)]
    [InlineData(HttpStatusCode.ServiceUnavailable, Gw2ApiErrorKind.ServerError)]
    [InlineData(HttpStatusCode.Forbidden, Gw2ApiErrorKind.Unexpected)]
    public async Task Http_errors_become_readable_errors(HttpStatusCode status, Gw2ApiErrorKind kind)
    {
        using var wiki = Create(new StubHandler(_ => new HttpResponseMessage(status)));

        Assert.Equal(kind, (await Assert.ThrowsAsync<Gw2ApiException>(() => wiki.GetWikitextAsync("X"))).Kind);
    }

    [Fact]
    public async Task Without_a_connection_the_wiki_is_offline()
    {
        using var wiki = Create(new ThrowingHandler(new HttpRequestException("no network")));

        Assert.Equal(Gw2ApiErrorKind.Offline, (await Assert.ThrowsAsync<Gw2ApiException>(() => wiki.GetWikitextAsync("X"))).Kind);
    }

    [Fact]
    public async Task An_oversized_answer_is_not_read()
    {
        var huge = "{\"parse\":{\"wikitext\":\"" + new string('a', WikiClient.MaxResponseBytes) + "\"}}";
        using var wiki = Create(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(huge))),
        }));

        var error = await Assert.ThrowsAsync<Gw2ApiException>(() => wiki.GetWikitextAsync("X"));

        Assert.Contains("groot", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Requests_wait_for_each_other_with_a_pause_in_between()
    {
        var handler = new StubHandler(_ => StubHandler.Json("""{"parse":{"wikitext":"x"}}"""));
        using var wiki = Create(handler, TimeSpan.FromMilliseconds(150));
        var clock = Stopwatch.StartNew();

        await Task.WhenAll(wiki.GetWikitextAsync("A"), wiki.GetWikitextAsync("B"), wiki.GetWikitextAsync("C"));

        Assert.Equal(3, handler.Requests.Count);
        Assert.True(clock.ElapsedMilliseconds >= 280, $"three requests took only {clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void The_older_answer_format_is_understood_too() =>
        Assert.Equal("oud", WikiClient.Wikitext(Encoding.UTF8.GetBytes("""{"parse":{"wikitext":{"*":"oud"}}}""")));
}
