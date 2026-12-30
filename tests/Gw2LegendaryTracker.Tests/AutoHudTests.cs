using System.Buffers.Binary;
using System.Text;
using Gw2LegendaryTracker.App.ViewModels;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Combat;
using Gw2LegendaryTracker.Infrastructure.Gw2;
using Gw2LegendaryTracker.Infrastructure.Mumble;

namespace Gw2LegendaryTracker.Tests;

public sealed class AutoHudTests
{
    [Fact]
    public void Justice_chapters_use_the_replacement_bar_even_without_imported_slot_names()
    {
        var library = new PracticeLibrary();
        var plan = new PracticePlan("Firebrand", "Report", [], []);
        var weapon = new WeaponBar("Axe", "Torch");
        var tome = WeaponBar.Resolve([new(WeaponBar.Justice, 2, 40635, .9, .3),
            new(WeaponBar.Justice, 5, 42898, .9, .3)]);
        Assert.Equal(WeaponBar.Justice, tome.Main);
        Assert.Equal("F1", library.Key(plan, new(44364, "Open", 0)));
        Assert.Equal("F1", library.HudSlot(plan, new(68647, "Open", 0)));
        Assert.Equal("F1", library.Key(plan, new(41380, "Stow", 0)));
        int[] chapters = [41258, 40635, 42449, 40015, 42898];
        for (var i = 0; i < chapters.Length; i++)
        {
            var step = new PracticeStep(chapters[i], "Chapter", 0);
            var slot = "12345"[i].ToString();
            Assert.NotNull(weapon.Requirement(step));
            Assert.NotNull(tome.ConfirmWith(weapon).Requirement(step));
            Assert.Null(tome.ConfirmWith(tome).Requirement(step));
            Assert.Equal(slot, library.HudSlot(plan, step));
            library.HudKeys[slot] = "Shift+" + slot;
            var layout = new HudLayout(55, [new(slot, 100, 50, 52)]);
            Assert.Equal("Shift+" + slot, library.Highlight(plan, layout, step, null)?.Key);
        }
        Assert.Equal("Stow tome", tome.Requirement(new(45047, "Axe", 0, "Weapon_1")));
    }

    [Fact]
    public void Overlay_anchors_ignore_small_jitter_but_follow_new_positions_and_slot_changes()
    {
        var original = new HudLayout(55, [new("1", 100, 50, 52)]);
        var jitter = new HudLayout(55.2, [new("1", 102, 49, 52)]);
        Assert.Same(original, jitter.Stabilize(original));
        var moved = new HudLayout(55, [new("1", 105, 50, 52)]);
        Assert.Same(moved, moved.Stabilize(original));
        var changed = new HudLayout(55, [new("F1", 100, 50, 52)]);
        Assert.Same(changed, changed.Stabilize(original));
    }

    [Fact]
    public void Highlight_follows_visible_slot_even_when_physical_key_changes()
    {
        var library = new PracticeLibrary();
        var tome = new PracticeStep(44364, "Tome of Justice", 0, "Profession_1");
        var plan = new PracticePlan("Firebrand", "Guide", [tome], []);
        var icon = new HudIcon("F1", 42, 84, 34);
        var layout = new HudLayout(55, [icon]);
        Assert.Equal("Slot F1", library.Highlight(plan, layout, tome, null)?.Key);
        library.HudKeys["F1"] = "M4";
        var cue = library.Highlight(plan, layout, tome, 1.5m);
        Assert.NotNull(cue);
        Assert.Same(icon, cue.Icon);
        Assert.Equal("M4", cue.Key);
        Assert.Contains("pages", cue.Tip);
        Assert.Equal(1.5m, cue.Seconds);
        Assert.Null(library.Highlight(plan, layout, null, null));
        Assert.Null(library.Highlight(plan, new HudLayout(55, []), tome, null));
        Assert.Null(library.Highlight(plan with { Source = "Manual" }, layout, tome, null));
    }

    [Fact]
    public void Read_complete_shift_label_and_reject_noise_partial_glyphs_and_colored_backgrounds()
    {
        var image = new byte[HudKeyLabels.Width * HudKeyLabels.Height * 4];
        void Draw(int left, int width, int[] rows)
        {
            for (var y = 0; y < rows.Length; y++)
            for (var x = 0; x < width; x++)
                if ((rows[y] & (1 << (width - 1 - x))) != 0)
                    image.AsSpan(((y + 2) * HudKeyLabels.Width + left + x) * 4, 4).Fill(245);
        }
        Assert.Null(HudKeyLabels.Read(image));
        Draw(21, 5, [31,16,16,16,30,16,16,16,31]);
        Assert.Null(HudKeyLabels.Read(image));
        Draw(7, 5, [15,16,16,24,12,3,1,1,30]);
        Draw(14, 5, [0,0,4,4,31,4,4,0,0]);
        Assert.Equal("S+E", HudKeyLabels.Read(image));
        for (var i = 0; i < image.Length; i += 4) image[i] = 50;
        Assert.Null(HudKeyLabels.Read(image));
        var random = new Random(13);
        for (var trial = 0; trial < 80; trial++)
        {
            random.NextBytes(image);
            Assert.Null(HudKeyLabels.Read(image));
        }
        var noise = new byte[1040 * 215];
        random.NextBytes(noise);
        Assert.Null(HudLayout.Find(noise, 1040, 215, 3));
    }

    [Fact]
    public void Visible_keys_are_transient_and_preserve_explicit_skill_and_slot_choices()
    {
        var library = new PracticeLibrary();
        var tome = new PracticeStep(44364, "Tome of Justice", 0, "Profession_1");
        var skill = new PracticeStep(19, "Weapon", 100, "Weapon_4");
        var plan = new PracticePlan("Firebrand", "Guide", [tome, skill], []);
        library.HudKeys["F1"] = "M4";
        library.HudKeys["4"] = "E";
        Assert.Equal("M4", library.Key(plan, tome));
        Assert.Equal("E", library.Key(plan, skill));
        Assert.Contains("pages", SkillLesson.Tip(tome, null));
        library.ProfessionKeys[0] = "X";
        Assert.Equal("X", library.Key(plan, tome));
        plan.Bindings[skill.Id] = "Z";
        Assert.Equal("Z", library.Key(plan, skill));
        Assert.DoesNotContain("M4", System.Text.Json.JsonSerializer.Serialize(library));
    }

    [Theory]
    [InlineData(800, 170, 45)]
    [InlineData(1040, 215, 55)]
    [InlineData(1600, 360, 90)]
    public void Detection_needs_bar_edges_and_scales_to_the_client(int width, int height, int unit)
    {
        var pixels = new byte[width * height];
        Array.Fill(pixels, (byte)94);
        Assert.Null(HudLayout.Find(pixels, width, height, 3));
        for (var i = 0; i <= 5; i++)
        {
            foreach (var side in new[] { -1, 1 })
            {
                var x = width / 2 + side * (int)Math.Round((.9 + i) * unit);
                for (var y = height - (int)(1.36 * unit); y <= height - (int)(.42 * unit); y++)
                    pixels[y * width + x] = 0;
            }
        }
        var result = HudLayout.Find(pixels, width, height, 3);
        Assert.NotNull(result);
        Assert.InRange(result.Pitch, unit - .5, unit + .5);
        Assert.Equal("1234567890", string.Concat(result.Icons.Select(i => i.Slot)));
        Assert.All(result.Icons, s =>
        {
            Assert.InRange(s.X, 0, width - s.Size);
            Assert.InRange(s.Y, 0, height - s.Size);
        });
    }

    [Fact]
    public void Mumble_identity_recognizes_active_profession_and_map_without_copying_character_name()
    {
        var data = new byte[MumbleLinkLayout.Size];
        Encoding.Unicode.GetBytes("""{"name":"Private","profession":1,"spec":62,"uisz":1}""").CopyTo(data, MumbleLinkLayout.Identity);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(MumbleLinkLayout.ContextProcessId), 400);
        data[MumbleLinkLayout.ContextUiState] = 1;
        var player = MumbleLinkLayout.ReadProfession(data);
        Assert.NotNull(player);
        Assert.Equal("Firebrand", player.Name);
        Assert.DoesNotContain("Private", player.ToString());
        Assert.True(player.MapOpen);
        Assert.False(player.Mounted);
        data[MumbleLinkLayout.ContextMountIndex] = 2;
        Assert.True(MumbleLinkLayout.ReadProfession(data)?.Mounted);
        Assert.Equal(400u, player.ProcessId);
        Assert.False(player.Matches(PracticeLibrary.Trials[0].Guide));
        Assert.True(player.Matches(PracticeLibrary.Trials[^1].Guide));
        Assert.Null(player.Matches("https://dps.report/example"));
        Assert.Null(MumbleLinkLayout.ReadProfession(data.AsSpan(0, 500)));
        data[MumbleLinkLayout.Identity] = 0;
        Assert.Null(MumbleLinkLayout.ReadProfession(data));
    }

    [Fact]
    public void Home_offers_a_new_drill_after_switching_and_hides_it_when_offline()
    {
        var home = new HomeViewModel(null, _ => Assert.Fail("Reading a profession must not change session settings"));
        home.ObserveProfession(new GameProfession(1, 62, 1, 101, false));
        Assert.True(home.HasDrill);
        Assert.Contains("pages", home.Drill!.Topic);
        home.AnswerVisible = true;
        home.ObserveProfession(new GameProfession(3, 75, 1, 101, false));
        Assert.False(home.AnswerVisible);
        Assert.Contains("morph", home.Drill!.Topic);
        home.ObserveProfession(null);
        Assert.False(home.HasDrill);
    }

    [Fact]
    public async Task Active_bar_is_transient_and_applies_only_with_matching_spec_and_skills()
    {
        var handler = new StubHandler(_ => StubHandler.Json("""
        {"is_active":true,"build":{"profession":"Guardian","specializations":[null,{"id":42},{"id":62,"traits":[1,2,null]}],
         "skills":{"heal":5,"utilities":[3,1,2],"elite":9}}}
        """));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.guildwars2.com/") };
        var build = await new Gw2ApiClient(http).GetEquippedBuildAsync(TestData.Key, "Example Name");
        var request = Assert.Single(handler.Requests);
        Assert.Equal("/v2/characters/Example%20Name/buildtabs/active", request.RequestUri!.PathAndQuery);
        Assert.Equal(TestData.Key, request.Headers.Authorization?.Parameter);
        Assert.NotNull(build);
        Assert.True(build.Matches(new(1, 62, 1, 44, false)));
        Assert.False(build.Matches(new(1, 65, 1, 44, false)));
        var library = new PracticeLibrary { Equipped = build };
        var plan = new PracticePlan("Guide", "Guide", [], []) { Utilities = [new(1,"A",0), new(2,"B",0), new(3,"C",0)] };
        Assert.Equal("8", library.Key(plan, plan.Utilities[0]));
        var linked = plan with { Guide = PracticeLibrary.Trials[^1].Guide };
        Assert.False(library.UtilityConflict(linked, 0));
        Assert.False(build.AppliesTo(plan with { Utilities = [new(1,"A",0), new(1,"A",0), new(2,"B",0)] }));
        library.AssignUtility(linked, 0, 1);
        Assert.True(library.UtilityConflict(linked, 0));
        Assert.Null(library.Highlight(linked, new HudLayout(55, [new HudIcon("7", 12, 8, 51)]), linked.Utilities[0], 4m));
        Assert.False(library.UtilityConflict(linked, 2));
        Assert.False(build.AppliesTo(plan with { Utilities = [new(4,"D",0), new(2,"B",0), new(3,"C",0)] }));
        library.AssignUtility(plan, 0, 1);
        Assert.Equal("7", library.Key(plan, plan.Utilities[0]));
        Assert.Equal(3, build.Utilities[0]);
        Assert.DoesNotContain("Equipped", System.Text.Json.JsonSerializer.Serialize(library));
    }
}
