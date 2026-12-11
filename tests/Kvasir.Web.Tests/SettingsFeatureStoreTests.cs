using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Settings;
using Kvasir.Web.Modules.Aha;
using Kvasir.Web.Services;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>The Local mode's store writes the brief files the user's settings switch on.</summary>
public sealed class SettingsFeatureStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kvasir-web-tests", Guid.NewGuid().ToString("N"));
    private readonly SettingsStore _settings;
    private readonly SettingsFeatureStore _store;

    public SettingsFeatureStoreTests()
    {
        _settings = new SettingsStore(Path.Combine(_root, "settings.json"));
        var initial = _settings.Load();
        initial.FeaturesFolder = Path.Combine(_root, "features");
        _settings.Save(initial);
        _store = new SettingsFeatureStore(_settings, TimeProvider.System, [new BriefFile(), new PlanningPageFile(), new AhaFeatureFile()]);
    }

    public void Dispose()
    {
        _store.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string FileOf(FeatureSession session, string name) => Path.Combine(_root, "features", session.Slug, name);

    [Fact]
    public async Task The_aha_file_follows_the_switch_in_the_settings_from_the_next_save_on()
    {
        var session = await _store.CreateAsync("Parcel reminders", null, Ct);
        File.Exists(FileOf(session, "brief.md")).ShouldBeTrue();
        File.Exists(FileOf(session, "planning-page.md")).ShouldBeTrue();
        File.Exists(FileOf(session, "aha-feature.md")).ShouldBeFalse();

        var on = _settings.Load();
        AhaSettings.SetFile(on, true);
        _settings.Save(on);
        new BriefEditor(TimeProvider.System).AddByRequester(session, BriefSection.Goals, null, "Fewer parcels go back.");
        await _store.SaveAsync(session, Ct);

        File.ReadAllText(FileOf(session, "aha-feature.md")).ShouldContain("- Fewer parcels go back.");

        var off = _settings.Load();
        AhaSettings.SetFile(off, false);
        _settings.Save(off);
        await _store.SaveAsync(session, Ct);

        File.Exists(FileOf(session, "aha-feature.md")).ShouldBeFalse();
        File.Exists(FileOf(session, "planning-page.md")).ShouldBeTrue();
    }
}
