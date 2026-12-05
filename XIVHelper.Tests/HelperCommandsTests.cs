using XIVHelper;
using Xunit;

public class HelperCommandsTests
{
    [Theory]
    [InlineData("", HelperCommand.Window, "")]
    [InlineData("   ", HelperCommand.Window, "")]
    [InlineData("button", HelperCommand.OpenWindow, "")]        // the window's command until 2026-12-01: it opened, never closed
    [InlineData("overlays", HelperCommand.Overlays, "")]
    [InlineData("overlays fix", HelperCommand.OverlaysFix, "")]
    [InlineData("  Overlays   fix ", HelperCommand.Unknown, "")]  // the repair is spelled exactly, as before
    [InlineData("  overlays   fix ", HelperCommand.OverlaysFix, "")]
    [InlineData("overlays fix now", HelperCommand.Unknown, "")]
    [InlineData("fix", HelperCommand.Unknown, "")]               // the repair's name until 2026-11-18
    [InlineData("horn", HelperCommand.Horn, "")]
    [InlineData("horn now north", HelperCommand.Horn, "now north")]
    [InlineData("stance off", HelperCommand.Stance, "off")]
    [InlineData("STANCE", HelperCommand.Stance, "")]
    [InlineData("setup", HelperCommand.Setup, "")]
    [InlineData("setup save", HelperCommand.Setup, "save")]
    [InlineData("bar", HelperCommand.Bar, "")]
    [InlineData("bar off", HelperCommand.Bar, "off")]
    [InlineData(" BAR  On ", HelperCommand.Bar, "On")]
    [InlineData("button now", HelperCommand.Unknown, "")]
    [InlineData("status", HelperCommand.Unknown, "")]
    public void The_words_after_the_command_pick_what_it_does(string args, HelperCommand command, string words)
        => Assert.Equal((command, words), HelperCommands.Parse(args));

    [Fact]
    public void No_word_is_the_window_and_never_the_repair()
    {
        Assert.Equal(HelperCommand.Window, HelperCommands.Parse("").Command);
        Assert.NotEqual(HelperCommand.OverlaysFix, HelperCommands.Parse("overlays").Command);
        // a macro written for the old command must not close a window that is open
        Assert.NotEqual(HelperCommands.Parse("").Command, HelperCommands.Parse("button").Command);
    }

    [Fact]
    public void An_unknown_word_is_answered_with_the_commands_there_are()
    {
        var line = HelperCommands.UnknownLine(" fix ");
        Assert.StartsWith("\"fix\" is not a command here.", line);
        foreach (var word in new[] { "/helper overlays fix", "/helper horn", "/helper stance", "/helper setup", "/helper bar" })
            Assert.Contains(word, line);
    }

    [Fact]
    public void The_help_names_every_command()
    {
        foreach (var word in new[] { "overlays", "overlays fix", "horn", "stance", "setup", "window", "bar: hide all", "bar on|off" })
            Assert.Contains(word, HelperCommands.Help);
    }
}
