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

        if (!ModifierArgs.TryParse(cli, out var modifiers, out var positional, out var modifierError))
            return JsonOutput.Error(modifierError!, 2);

        if (positional.Count < 2)
            return JsonOutput.Error("Usage: ai-hands click <x> <y> [--button left|right|middle] [--double] [--modifiers ctrl,shift,alt,win] [--window <title>]", 2);

        if (!int.TryParse(positional[0], out int x) || !int.TryParse(positional[1], out int y))
            return JsonOutput.Error("x and y must be integers", 2);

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
