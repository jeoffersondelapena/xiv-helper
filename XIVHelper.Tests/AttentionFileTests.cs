using Xunit;

namespace XIVHelper.Tests;

public class AttentionFileTests
{
    [Fact]
    public void A_note_replaces_its_sources_line_and_leaves_the_others()
    {
        var text = AttentionFile.Lines("IINACT: the parser stalled on Dec 3 at 10:41 AM\nRSRButton: old\n", "RSRButton", "could not be set up on Dec 3 at 12:00 PM");
        Assert.Equal("IINACT: the parser stalled on Dec 3 at 10:41 AM\nRSRButton: could not be set up on Dec 3 at 12:00 PM\n", text);
    }

    [Fact]
    public void A_null_note_clears_the_line()
    {
        Assert.Equal("", AttentionFile.Lines("RSRButton: old\n", "RSRButton", null));
    }
}
