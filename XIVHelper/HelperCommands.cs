namespace XIVHelper;

public enum HelperCommand
{
    Window,       // open it, or close it when it is open
    OpenWindow,
    Overlays,
    OverlaysFix,
    Horn,
    Stance,
    Setup,
    Bar,
    Unknown,
}

/// <summary>What the words after /helper ask for.</summary>
public static class HelperCommands
{
    public const string Help = "no word: this plugin's window; overlays: how the parser and the renderer are; overlays fix: restart or load whichever of the two is unwell; "
                               + "horn on|off: go back into the horn after its timer; stance on|off: in an alliance raid, keep RSR from raising the tank stance while another tank has one; "
                               + "setup: whether this character's mods and Customize+ edits are still as saved; "
                               + "bar: hide all of this plugin's server info bar entries, or show them again (bar on|off sets it)";

    /// <summary>The command and the words left for it. Until 2026-12-01 no word printed the overlays' state and
    /// "button" opened the window; "button" still does, so a macro written then keeps working.</summary>
    public static (HelperCommand Command, string Words) Parse(string args)
    {
        var words = args.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return (HelperCommand.Window, "");
        var rest = string.Join(' ', words.Skip(1));
        switch (words[0].ToLowerInvariant())
        {
            case "button":
                return rest.Length == 0 ? (HelperCommand.OpenWindow, "") : (HelperCommand.Unknown, "");
            case "overlays":
                return rest.Length == 0 ? (HelperCommand.Overlays, "") : Doctor.IsRepair(args) ? (HelperCommand.OverlaysFix, "") : (HelperCommand.Unknown, "");
            case "horn":
                return (HelperCommand.Horn, rest);
            case "stance":
                return (HelperCommand.Stance, rest);
            case "setup":
                return (HelperCommand.Setup, rest);
            case "bar":
                return (HelperCommand.Bar, rest);
            default:
                return (HelperCommand.Unknown, "");
        }
    }

    public static string UnknownLine(string args)
        => $"\"{args.Trim()}\" is not a command here. /helper opens the window; the others are /helper overlays, /helper {Doctor.RepairWords}, /helper horn, /helper stance, /helper setup and /helper bar.";
}
