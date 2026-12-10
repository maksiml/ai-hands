using AiHands.Automation;

namespace AiHands.Infrastructure;

/// <summary>
/// Parses the --modifiers option shared by the mouse commands.
/// </summary>
public static class ModifierArgs
{
    /// <summary>
    /// Reads the modifier keys from --modifiers and returns the positional arguments that remain.
    /// </summary>
    /// <param name="error">Set to a message when the option is present but invalid.</param>
    public static bool TryParse(CliParser cli, out List<string> modifiers, out List<string> positional, out string? error)
    {
        // Modifiers are separated by ',' or '+'. PowerShell splits an unquoted "ctrl,shift" into
        // separate arguments, so modifier names that land among the positionals are collected too.
        var hasOption = cli.Has("modifiers");
        modifiers = (cli.Get("modifiers") ?? "")
            .Split([',', '+'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        positional = new List<string>();
        foreach (var arg in cli.Positional)
        {
            if (hasOption && InputSimulator.IsModifierName(arg))
                modifiers.Add(arg);
            else
                positional.Add(arg);
        }
        modifiers = modifiers.Select(m => m.ToLowerInvariant()).Distinct().ToList();

        error = null;
        var unknown = modifiers.FirstOrDefault(m => !InputSimulator.IsModifierName(m));
        if (hasOption && (modifiers.Count == 0 || cli.Get("modifiers") == "true"))
            error = "--modifiers requires a value: ctrl, shift, alt, win (comma-separated)";
        else if (unknown is not null)
            error = $"Unknown modifier: {unknown} (expected ctrl, shift, alt, or win)";
        return error is null;
    }
}
