using AiHands.Automation;
using AiHands.Infrastructure;

namespace AiHands.Commands;

/// <summary>
/// Handles the "drag" CLI command for simulating mouse drags between two screen coordinates.
/// </summary>
public static class DragCommand
{
    private const string Usage = "Usage: ai-hands drag <startX> <startY> <endX> <endY> [--button left|right|middle] [--modifiers ctrl,shift,alt,win] [--duration <ms>] [--window <title>]";

    /// <summary>
    /// Executes the drag command with the given arguments.
    /// </summary>
    public static int Run(string[] args)
    {
        var cli = new CliParser(args);

        if (!ModifierArgs.TryParse(cli, out var modifiers, out var positional, out var modifierError))
            return JsonOutput.Error(modifierError!, 2);

        if (positional.Count < 4)
            return JsonOutput.Error(Usage, 2);

        if (!int.TryParse(positional[0], out int startX) || !int.TryParse(positional[1], out int startY) ||
            !int.TryParse(positional[2], out int endX) || !int.TryParse(positional[3], out int endY))
            return JsonOutput.Error("startX, startY, endX and endY must be integers", 2);

        var buttonStr = (cli.Get("button") ?? "left").ToLowerInvariant();
        MouseButton button;
        switch (buttonStr)
        {
            case "left": button = MouseButton.Left; break;
            case "right": button = MouseButton.Right; break;
            case "middle": button = MouseButton.Middle; break;
            default: return JsonOutput.Error($"Unknown button: {buttonStr} (expected left, right, or middle)", 2);
        }

        int duration = 300;
        if (cli.Has("duration") && (!int.TryParse(cli.Get("duration"), out duration) || duration < 0))
            return JsonOutput.Error("--duration must be a non-negative integer (milliseconds)", 2);

        var windowTitle = cli.Get("window");

        try
        {
            if (windowTitle is not null)
            {
                var hwnd = WindowManager.FindWindowHandle(windowTitle);
                WindowManager.FocusWindow(hwnd);
                var info = WindowManager.GetWindowInfo(hwnd);
                // Convert window-relative coords to screen coords
                startX += info.X;
                startY += info.Y;
                endX += info.X;
                endY += info.Y;
            }

            InputSimulator.Drag(startX, startY, endX, endY, button, duration, modifiers);
            return JsonOutput.Success(new
            {
                StartX = startX,
                StartY = startY,
                EndX = endX,
                EndY = endY,
                Button = buttonStr,
                Modifiers = modifiers,
                Duration = duration
            });
        }
        catch (Exception ex)
        {
            return JsonOutput.Error(ex.Message);
        }
    }
}
