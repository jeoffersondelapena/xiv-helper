using XIVHelper;
using Xunit;

public class DevPluginTests
{
    private sealed class Dev
    {
        public int Reread;
        public void ReloadManifest() => Reread++;
    }

    private sealed class Broken
    {
        public void ReloadManifest() => throw new InvalidOperationException("Could not reload manifest.");
    }

    private sealed class Installed;

    [Fact]
    public void A_dev_plugins_manifest_is_read_again_and_another_plugin_has_none_to_read()
    {
        var dev = new Dev();
        Assert.True(DevPlugin.RereadManifest(dev));
        Assert.Equal(1, dev.Reread);
        Assert.False(DevPlugin.RereadManifest(new Installed()));
    }

    [Fact]
    public void A_manifest_that_cannot_be_read_again_is_an_error_the_caller_hears() =>
        Assert.Equal("Could not reload manifest.",
            Assert.Throws<System.Reflection.TargetInvocationException>(() => DevPlugin.RereadManifest(new Broken())).InnerException!.Message);

    [Theory]
    [InlineData("{\"ApplicableVersion\": \"2026.11.25.0000.0000\", \"DalamudApiLevel\": 15}", "2026.11.25.0000.0000")]
    [InlineData("\uFEFF{\"ApplicableVersion\": \"any\"}", "any")]
    [InlineData("{\"applicableversion\": \"2026.11.03.0000.0000\"}", "2026.11.03.0000.0000")]
    [InlineData("{ // built by CI\n \"ApplicableVersion\": \"2026.11.03.0000.0000\", }", "2026.11.03.0000.0000")]
    [InlineData("{\"DalamudApiLevel\": 15}", null)]
    [InlineData("{\"ApplicableVersion\": 7}", null)]
    public void A_manifest_names_the_game_version_its_build_is_for(string manifest, string? version)
    {
        Assert.True(DevPlugin.TryApplicable(manifest, out var read));
        Assert.Equal(version, read);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"ApplicableVersion\": \"2026.11")]
    [InlineData("[]")]
    [InlineData("not json")]
    public void What_is_no_manifest_is_told_apart_from_a_manifest_that_names_no_version(string text) =>
        Assert.False(DevPlugin.TryApplicable(text, out _));

    // Dalamud's GameVersion: up to five numbers, a missing one below zero, "any" never older
    [Theory]
    [InlineData("2026.11.03.0000.0000", "2026.11.25.0000.0000", true)]
    [InlineData("2026.9.30.0000.0000", "2026.10.01.0000.0000", true)]
    [InlineData("2026.11.25.0000.0000", "2026.11.25.0000.0001", true)]
    [InlineData("2026.11.03", "2026.11.25.0000.0000", true)]
    [InlineData("2026.11.25", "2026.11.25.0000.0000", true)]
    [InlineData(" 2026.11.03.0000.0000", "2026.11.25.0000.0000", true)]
    [InlineData("2026.11.25.0000.0000", "2026.11.25.0000.0000", false)]
    [InlineData("2026.12.09.0000.0000", "2026.11.25.0000.0000", false)]
    [InlineData("2026.11.25.0000.0000", "2026.11.25", false)]
    [InlineData("any", "2026.11.25.0000.0000", false)]
    [InlineData("ANY", "2026.11.25.0000.0000", false)]
    [InlineData(null, "2026.11.25.0000.0000", false)]
    [InlineData("2026.11.03.0000.0000", null, false)]
    [InlineData("2026.11.03.0000.0000", "unknown", false)]
    [InlineData("2026.11.03.0000.x", "2026.11.25.0000.0000", false)]
    [InlineData("2026.11.03.0000.0000.1", "2026.11.25.0000.0000", false)]
    [InlineData("2026.11.-3.0000.0000", "2026.11.25.0000.0000", false)]
    public void Only_a_build_for_an_older_game_version_is_refused(string? applicable, string? game, bool refused) =>
        Assert.Equal(refused, DevPlugin.Refused(applicable, game));
}
