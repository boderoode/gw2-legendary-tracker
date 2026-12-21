using Gw2LegendaryTracker.App.ViewModels;
using Gw2LegendaryTracker.Core.Settings;
using Gw2LegendaryTracker.Infrastructure.Persistence;

namespace Gw2LegendaryTracker.Tests;

public sealed class HomeViewModelTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("Unknown")]
    public void Home_ignores_missing_or_unknown_activities(string? name)
    {
        var home = new HomeViewModel(new SessionSettings(name), _ => Assert.Fail("Unexpected save"));
        home.ContinueCommand.Execute(null);
        Assert.True(home.Choosing);
        Assert.False(home.CanContinue);
    }

    [Fact]
    public void Continue_restores_selected_scale_and_raid_independently()
    {
        SessionSettings? saved = null;
        var home = new HomeViewModel(null, s => saved = s);
        home.StartCommand.Execute("Fractals");
        home.Handbook.Scale = home.Handbook.Scales[99];
        home.StartCommand.Execute("Raids");
        home.Handbook.Raid = home.Handbook.Raids[3];
        home.Handbook.Boss = home.Handbook.Raid.Encounters[2];

        var reopened = new HomeViewModel(saved, _ => { });
        reopened.ContinueCommand.Execute(null);
        Assert.Equal("Samarog", reopened.Handbook.Boss.Name);
        reopened.StartCommand.Execute("Fractals");
        Assert.Equal(100, reopened.Handbook.Scale?.Level);
        Assert.Equal("Eparch", reopened.Handbook.Boss.Name);
    }

    [Fact]
    public async Task Story_survives_switching_to_masteries_and_reopening_the_database()
    {
        using var temp = new TempDatabase();
        await temp.Database.MigrateAsync();
        var store = new SqliteSettingsStore(temp.Database);
        var settings = new AppSettings { SelectedMainTab = MainTabs.Collections, SelectedLegendaryId = "test" };
        var home = new HomeViewModel(settings.Session, s => settings = settings with { Session = s });
        home.StartCommand.Execute("Story");
        home.Chapter = "  Chapter 1  ";
        home.Objective = "Meet my allies";
        home.SaveStoryCommand.Execute(null);
        home.Objective = " ";
        home.SaveStoryCommand.Execute(null);
        Assert.Equal("Meet my allies", home.StoryStep);
        home.Reset();
        home.StartCommand.Execute("Masteries");
        Assert.True(home.IsMasteries);
        await store.SaveAsync(settings);

        var loaded = await store.LoadAsync();
        Assert.Equal(MainTabs.Collections, loaded.SelectedMainTab);
        Assert.Equal("test", loaded.SelectedLegendaryId);
        var reopened = new HomeViewModel(loaded.Session, _ => { });
        reopened.StartCommand.Execute("Story");
        Assert.Equal("Chapter 1", reopened.Chapter);
        Assert.Equal("Meet my allies", reopened.StoryStep);
    }
}
