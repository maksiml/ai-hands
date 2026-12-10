using AiHands.Automation;
using AiHands.Infrastructure;

namespace AiHands.Commands;

/// <summary>
/// Handles the "click" CLI command for simulating mouse clicks at screen coordinates.
/// </summary>
public static class ClickCommand
{
    /// <summary>
    /// Executes the click command with the given arguments.
    /// </summary>
    public static int Run(string[] args)
    {
        var cli = new CliParser(args);

        // Modifiers are separated by ',' or '+'. PowerShell splits an unquoted "ctrl,shift" into
        // separate arguments, so modifier names that land among the positionals are collected too.
        var modifiers = (cli.Get("modifiers") ?? "")
            .Split([',', '+'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        var positional = new List<string>();
        foreach (var arg in cli.Positional)
        {
            if (cli.Has("modifiers") && InputSimulator.IsModifierName(arg))
                modifiers.Add(arg);
            else
                positional.Add(arg);
        }
        modifiers = modifiers.Select(m => m.ToLowerInvariant()).Distinct().ToList();

        if (positional.Count < 2)
            return JsonOutput.Error("Usage: ai-hands click <x> <y> [--button left|right|middle] [--double] [--modifiers ctrl,shift,alt,win] [--window <title>]", 2);

        if (!int.TryParse(positional[0], out int x) || !int.TryParse(positional[1], out int y))
            return JsonOutput.Error("x and y must be integers", 2);

        if (cli.Has("modifiers") && modifiers.Count == 0)
            return JsonOutput.Error("--modifiers requires a value: ctrl, shift, alt, win (comma-separated)", 2);

        var unknown = modifiers.FirstOrDefault(m => !InputSimulator.IsModifierName(m));
        if (unknown is not null)
            return JsonOutput.Error($"Unknown modifier: {unknown} (expected ctrl, shift, alt, or win)", 2);

        var buttonStr = cli.Get("button") ?? "left";
        var button = buttonStr.ToLowerInvariant() switch
        {
            "left" => MouseButton.Left,
            "right" => MouseButton.Right,
            "middle" => MouseButton.Middle,
            _ => MouseButton.Left
        };
        var doubleClick = cli.Has("double");
        var windowTitle = cli.Get("window");

        try
        {
            if (windowTitle is not null)
            {
                var hwnd = WindowManager.FindWindowHandle(windowTitle);
                WindowManager.FocusWindow(hwnd);
                var info = WindowManager.GetWindowInfo(hwnd);
                // Convert window-relative coords to screen coords
                x += info.X;
                y += info.Y;
            }

            InputSimulator.Click(x, y, button, doubleClick, modifiers);
            return JsonOutput.Success(new { X = x, Y = y, Button = buttonStr, Double = doubleClick, Modifiers = modifiers });
        }
        catch (Exception ex)
        {
            return JsonOutput.Error(ex.Message);
        }
    }
}
