namespace AgentDesk.Art;

public enum Season { None, Halloween, Winter }

/// <summary>What the windows show and which decorations are up.</summary>
/// <param name="Hour">Local hour, 0 to 23.</param>
public readonly record struct Ambience(int Hour, Season Season)
{
    public static Ambience At(DateTime local, bool decorations) => new(local.Hour, !decorations ? Season.None : (local.Month, local.Day) switch
    {
        (12, _) or (1, <= 6) => Season.Winter,
        (10, >= 18) => Season.Halloween,
        _ => Season.None,
    });

    public bool Night => Hour is < 6 or >= 20;
}

/// <summary>One whiteboard line: finished tasks and test runs today.</summary>
public readonly record struct BoardRow(int Tasks, int Passed, int Failed);
