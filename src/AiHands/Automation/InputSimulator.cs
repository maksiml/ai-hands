using System.Runtime.InteropServices;

namespace AiHands.Automation;

/// <summary>
/// Specifies which mouse button to use for a click action.
/// </summary>
public enum MouseButton { Left, Right, Middle }

/// <summary>
/// Simulates mouse clicks, keyboard input, key presses, and scroll events via Win32 SendInput.
/// </summary>
public static class InputSimulator
{
    #region P/Invoke

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int X, int Y);

    [DllImport("user32.dll")]
    private static extern short VkKeyScan(char ch);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint Type;
        public INPUTUNION U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx, dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    private const uint INPUT_MOUSE = 0;
    private const uint INPUT_KEYBOARD = 1;

    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
    private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
    private const uint MOUSEEVENTF_WHEEL = 0x0800;
    private const uint MOUSEEVENTF_HWHEEL = 0x1000;
    private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;
    private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;

    private const ushort VK_SHIFT = 0x10;
    private const ushort VK_CONTROL = 0x11;
    private const ushort VK_MENU = 0x12;
    private const ushort VK_LWIN = 0x5B;

    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_UNICODE = 0x0004;
    private const uint KEYEVENTF_SCANCODE = 0x0008;

    private const uint MAPVK_VK_TO_VSC = 0;

    #endregion

    /// <summary>
    /// Performs a mouse click at the specified screen coordinates.
    /// </summary>
    /// <param name="modifiers">Modifier key names (ctrl, shift, alt, win) held down for the whole click.</param>
    public static void Click(int x, int y, MouseButton button = MouseButton.Left, bool doubleClick = false,
        IReadOnlyList<string>? modifiers = null)
    {
        var modifierVks = (modifiers ?? []).Select(MapModifierName).Distinct().ToArray();

        SetCursorPos(x, y);
        Thread.Sleep(10); // Small delay for cursor to settle

        var (downFlag, upFlag) = ButtonFlags(button);

        // Modifier key-downs, the click, and modifier key-ups go into the input stream as one
        // SendInput batch, so nothing can interleave and the target sees the modifiers as held
        // when it handles the mouse-down message.
        var modifiersDown = modifierVks.Select(vk => KeyInput(vk, false));
        var modifiersUp = modifierVks.Reverse().Select(vk => KeyInput(vk, true));
        INPUT[] click = [MouseInput(downFlag), MouseInput(upFlag)];

        if (!doubleClick)
        {
            SendBatch([.. modifiersDown, .. click, .. modifiersUp]);
            return;
        }

        // Double click: modifiers stay held across both clicks.
        SendBatch([.. modifiersDown, .. click]);
        try
        {
            Thread.Sleep(30);
            SendBatch(click);
        }
        finally
        {
            if (modifierVks.Length > 0)
                SendBatch([.. modifiersUp]);
        }
    }

    /// <summary>
    /// Drags the mouse from one screen position to another with a button held down.
    /// </summary>
    /// <param name="durationMs">Time spent moving the cursor from start to end.</param>
    /// <param name="modifiers">Modifier key names (ctrl, shift, alt, win) held down for the whole drag.</param>
    public static void Drag(int startX, int startY, int endX, int endY, MouseButton button = MouseButton.Left,
        int durationMs = 300, IReadOnlyList<string>? modifiers = null)
    {
        var modifierVks = (modifiers ?? []).Select(MapModifierName).Distinct().ToArray();
        var (downFlag, upFlag) = ButtonFlags(button);

        SetCursorPos(startX, startY);
        Thread.Sleep(10); // Small delay for cursor to settle

        SendBatch([.. modifierVks.Select(vk => KeyInput(vk, false)), MouseInput(downFlag)]);
        try
        {
            Thread.Sleep(DragSettleMs); // Let the target process the button-down before the cursor moves

            // Real move events along the path: targets detect a drag from mouse-move messages
            // that cross the system drag threshold while the button is held.
            int steps = Math.Max(MinDragSteps, durationMs / DragStepMs);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 1; i <= steps; i++)
            {
                long dueMs = (long)durationMs * i / steps;
                while (clock.ElapsedMilliseconds < dueMs)
                    Thread.Sleep(1);

                SendBatch([MoveInput(
                    startX + (int)Math.Round((endX - startX) * (double)i / steps),
                    startY + (int)Math.Round((endY - startY) * (double)i / steps))]);
            }

            Thread.Sleep(DragSettleMs); // Let the drop target see the final position before release
        }
        finally
        {
            SendBatch([MouseInput(upFlag)]);
            if (modifierVks.Length > 0)
            {
                // Drop targets read the live key state when they handle the button-up, so the
                // modifiers must still be down at that point (releasing Ctrl in the same batch
                // turns an Explorer copy-drag into a move).
                Thread.Sleep(DragSettleMs);
                SendBatch([.. modifierVks.Reverse().Select(vk => KeyInput(vk, true))]);
            }
        }
    }

    /// <summary>
    /// Returns true if the name is a modifier key accepted by <see cref="Click"/> and <see cref="Drag"/>.
    /// </summary>
    public static bool IsModifierName(string name) => TryMapModifierName(name, out _);

    /// <summary>
    /// Types a string of text using Unicode key events.
    /// </summary>
    public static void TypeText(string text, int delayMs = 30)
    {
        foreach (char c in text)
        {
            // Send key-down
            var down = new INPUT
            {
                Type = INPUT_KEYBOARD,
                U = new INPUTUNION
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = (ushort)c,
                        dwFlags = KEYEVENTF_UNICODE
                    }
                }
            };
            SendInput(1, [down], Marshal.SizeOf<INPUT>());

            // Brief pause to let the app process the key-down before key-up
            Thread.Sleep(5);

            // Send key-up
            var up = new INPUT
            {
                Type = INPUT_KEYBOARD,
                U = new INPUTUNION
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = (ushort)c,
                        dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP
                    }
                }
            };
            SendInput(1, [up], Marshal.SizeOf<INPUT>());

            if (delayMs > 0)
                Thread.Sleep(delayMs);
        }
    }

    /// <summary>
    /// Sends a key combination such as "ctrl+s" or "alt+f4".
    /// </summary>
    public static void KeyPress(string keyCombo)
    {
        var keys = keyCombo.ToLowerInvariant().Split('+').Select(k => k.Trim()).ToArray();
        var vkCodes = keys.Select(MapKeyName).ToArray();

        // All key-downs, then key-ups in reverse order, as one SendInput batch
        var downs = vkCodes.Select(vk => KeyInput(vk, false));
        var ups = vkCodes.Reverse().Select(vk => KeyInput(vk, true));
        SendBatch([.. downs, .. ups]);
    }

    /// <summary>
    /// Sends a mouse scroll event, optionally at a specific screen position.
    /// </summary>
    public static void Scroll(int amount, int x = -1, int y = -1, bool horizontal = false)
    {
        if (x >= 0 && y >= 0)
            SetCursorPos(x, y);

        var input = new INPUT
        {
            Type = INPUT_MOUSE,
            U = new INPUTUNION
            {
                mi = new MOUSEINPUT
                {
                    mouseData = (uint)(amount * 120), // WHEEL_DELTA = 120
                    dwFlags = horizontal ? MOUSEEVENTF_HWHEEL : MOUSEEVENTF_WHEEL
                }
            }
        };

        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    private const int DragStepMs = 10;
    private const int MinDragSteps = 10;
    private const int DragSettleMs = 50;

    private static (uint Down, uint Up) ButtonFlags(MouseButton button) => button switch
    {
        MouseButton.Right => (MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_RIGHTUP),
        MouseButton.Middle => (MOUSEEVENTF_MIDDLEDOWN, MOUSEEVENTF_MIDDLEUP),
        _ => (MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP)
    };

    // Absolute move in virtual-desktop coordinates, normalized to 0..65535 and rounded up so
    // the system's conversion back to pixels lands exactly on (x, y).
    private static INPUT MoveInput(int x, int y)
    {
        int left = GetSystemMetrics(SM_XVIRTUALSCREEN), top = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int width = GetSystemMetrics(SM_CXVIRTUALSCREEN), height = GetSystemMetrics(SM_CYVIRTUALSCREEN);
        return new INPUT
        {
            Type = INPUT_MOUSE,
            U = new INPUTUNION
            {
                mi = new MOUSEINPUT
                {
                    dx = (int)(((long)(x - left) * 65536 + width - 1) / width),
                    dy = (int)(((long)(y - top) * 65536 + height - 1) / height),
                    dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK
                }
            }
        };
    }

    private static INPUT MouseInput(uint flags) => new()
    {
        Type = INPUT_MOUSE,
        U = new INPUTUNION
        {
            mi = new MOUSEINPUT { dwFlags = flags }
        }
    };

    private static INPUT KeyInput(ushort vk, bool keyUp) => new()
    {
        Type = INPUT_KEYBOARD,
        U = new INPUTUNION
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                wScan = (ushort)MapVirtualKey(vk, MAPVK_VK_TO_VSC),
                dwFlags = (keyUp ? KEYEVENTF_KEYUP : 0) | (IsExtendedKey(vk) ? KEYEVENTF_EXTENDEDKEY : 0)
            }
        }
    };

    // Keys that a physical keyboard sends with the extended flag. Without it the navigation keys
    // are taken for their numpad twins, and Windows drops a held Shift around them when NumLock is on.
    private static bool IsExtendedKey(ushort vk) => vk is
        (>= 0x21 and <= 0x28)   // PageUp, PageDown, End, Home, arrows
        or 0x2C or 0x2D or 0x2E // PrintScreen, Insert, Delete
        or VK_LWIN or 0x90;     // Left Win, NumLock

    private static void SendBatch(INPUT[] inputs)
    {
        var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        if (sent != inputs.Length)
            throw new InvalidOperationException(
                $"SendInput injected {sent} of {inputs.Length} events (Win32 error {Marshal.GetLastWin32Error()}); input may be blocked by a higher-privilege window");
    }

    private static bool TryMapModifierName(string name, out ushort vk)
    {
        vk = name.Trim().ToLowerInvariant() switch
        {
            "ctrl" or "control" => VK_CONTROL,
            "shift" => VK_SHIFT,
            "alt" or "menu" => VK_MENU,
            "win" or "windows" or "lwin" => VK_LWIN,
            _ => 0
        };
        return vk != 0;
    }

    private static ushort MapModifierName(string name) =>
        TryMapModifierName(name, out var vk)
            ? vk
            : throw new ArgumentException($"Unknown modifier: {name} (expected ctrl, shift, alt, or win)");

    private static ushort MapKeyName(string name) => name switch
    {
        "ctrl" or "control" => 0x11,  // VK_CONTROL
        "alt" or "menu" => 0x12,       // VK_MENU
        "shift" => 0x10,               // VK_SHIFT
        "win" or "windows" or "lwin" => 0x5B, // VK_LWIN
        "enter" or "return" => 0x0D,   // VK_RETURN
        "tab" => 0x09,                 // VK_TAB
        "esc" or "escape" => 0x1B,     // VK_ESCAPE
        "space" => 0x20,               // VK_SPACE
        "backspace" or "back" => 0x08, // VK_BACK
        "delete" or "del" => 0x2E,     // VK_DELETE
        "insert" or "ins" => 0x2D,     // VK_INSERT
        "home" => 0x24,                // VK_HOME
        "end" => 0x23,                 // VK_END
        "pageup" or "pgup" => 0x21,    // VK_PRIOR
        "pagedown" or "pgdn" => 0x22,  // VK_NEXT
        "up" => 0x26,                  // VK_UP
        "down" => 0x28,                // VK_DOWN
        "left" => 0x25,                // VK_LEFT
        "right" => 0x27,               // VK_RIGHT
        "f1" => 0x70, "f2" => 0x71, "f3" => 0x72, "f4" => 0x73,
        "f5" => 0x74, "f6" => 0x75, "f7" => 0x76, "f8" => 0x77,
        "f9" => 0x78, "f10" => 0x79, "f11" => 0x7A, "f12" => 0x7B,
        "printscreen" or "prtsc" => 0x2C, // VK_SNAPSHOT
        "scrolllock" => 0x91,          // VK_SCROLL
        "pause" => 0x13,               // VK_PAUSE
        "numlock" => 0x90,             // VK_NUMLOCK
        "capslock" => 0x14,            // VK_CAPITAL
        _ when name.Length == 1 => (ushort)(VkKeyScan(name[0]) & 0xFF),
        _ => throw new ArgumentException($"Unknown key: {name}")
    };
}
