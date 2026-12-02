using ImGui4NET;
using OpenTK.Windowing.GraphicsLibraryFramework;
using static ImGui4NET.ImGuiKey;

namespace ImGui4NET.Template.MultiPlatforms;

internal sealed unsafe class GlfwInput : IDisposable
{
    private enum Kind { KeyDown, KeyUp, Text, PointerDown, PointerMove, PointerUp, PointerCancel, Scroll }
    private readonly record struct InputEvent(Kind Kind, ImGuiKey Key = default, uint Codepoint = 0,
        int Button = 0, float X = 0, float Y = 0);

    private readonly Window* _window;
    private readonly Delegate[] _callbacks;
    private readonly Queue<InputEvent> _events = new();

    public GlfwInput(Window* window)
    {
        _window = window;
        GLFWCallbacks.CursorPosCallback cursor = (_, x, y) =>
        {
            ImGuiIO.AddMousePosEvent(ImGui.GetIO(), (float)x, (float)y);
            _events.Enqueue(new(Kind.PointerMove, X: (float)x, Y: (float)y));
        };
        GLFWCallbacks.CursorEnterCallback cursorEnter = (_, entered) =>
        {
            if (!entered)
                ImGuiIO.AddMousePosEvent(ImGui.GetIO(), -float.MaxValue, -float.MaxValue);
        };
        GLFWCallbacks.MouseButtonCallback mouse = (source, button, action, _) =>
        {
            bool down = action == InputAction.Press;
            GLFW.GetCursorPos(source, out double x, out double y);
            if ((uint)button < 5)
                ImGuiIO.AddMouseButtonEvent(ImGui.GetIO(), (int)button, (byte)(down ? 1 : 0));
            _events.Enqueue(new(down ? Kind.PointerDown : Kind.PointerUp, Button: (int)button, X: (float)x, Y: (float)y));
        };
        GLFWCallbacks.ScrollCallback scroll = (_, x, y) =>
        {
            ImGuiIO.AddMouseWheelEvent(ImGui.GetIO(), (float)x, (float)y);
            _events.Enqueue(new(Kind.Scroll, X: (float)x, Y: (float)y));
        };
        GLFWCallbacks.WindowFocusCallback focus = (_, focused) =>
        {
            ImGuiIO.AddFocusEvent(ImGui.GetIO(), (byte)(focused ? 1 : 0));
            if (!focused)
                _events.Enqueue(new(Kind.PointerCancel));
        };
        GLFWCallbacks.CharCallback text = (_, codepoint) =>
        {
            ImGuiIO.AddInputCharacter(ImGui.GetIO(), codepoint);
            _events.Enqueue(new(Kind.Text, Codepoint: codepoint));
        };
        GLFWCallbacks.KeyCallback key = (_, code, _, action, mods) =>
        {
            if (action == InputAction.Repeat)
                return;

            ImGuiIO* io = ImGui.GetIO();
            ImGuiIO.AddKeyEvent(io, ImGuiMod_Ctrl, Flag(mods, KeyModifiers.Control));
            ImGuiIO.AddKeyEvent(io, ImGuiMod_Shift, Flag(mods, KeyModifiers.Shift));
            ImGuiIO.AddKeyEvent(io, ImGuiMod_Alt, Flag(mods, KeyModifiers.Alt));
            ImGuiIO.AddKeyEvent(io, ImGuiMod_Super, Flag(mods, KeyModifiers.Super));
            ImGuiKey mapped = Map(code);
            if (mapped == ImGuiKey_None)
                return;

            bool down = action == InputAction.Press;
            ImGuiIO.AddKeyEvent(io, mapped, (byte)(down ? 1 : 0));
            _events.Enqueue(new(down ? Kind.KeyDown : Kind.KeyUp, Key: mapped));
        };

        _callbacks = [cursor, cursorEnter, mouse, scroll, focus, text, key];
        GLFW.SetCursorPosCallback(window, cursor);
        GLFW.SetCursorEnterCallback(window, cursorEnter);
        GLFW.SetMouseButtonCallback(window, mouse);
        GLFW.SetScrollCallback(window, scroll);
        GLFW.SetWindowFocusCallback(window, focus);
        GLFW.SetCharCallback(window, text);
        GLFW.SetKeyCallback(window, key);
    }

    public void Dispatch(IApplication app)
    {
        // Keep application code outside native GLFW callbacks.
        while (_events.TryDequeue(out InputEvent e))
        {
            switch (e.Kind)
            {
                case Kind.KeyDown: app.KeyDown(e.Key); break;
                case Kind.KeyUp: app.KeyUp(e.Key); break;
                case Kind.Text: app.TextInput(e.Codepoint); break;
                case Kind.PointerDown: app.PointerDown(e.Button, e.X, e.Y); break;
                case Kind.PointerMove: app.PointerMove(e.X, e.Y); break;
                case Kind.PointerUp: app.PointerUp(e.Button, e.X, e.Y); break;
                case Kind.PointerCancel: app.PointerCancel(); break;
                case Kind.Scroll: app.Scroll(e.X, e.Y); break;
            }
        }
    }

    public void Dispose()
    {
        GLFW.SetCursorPosCallback(_window, null);
        GLFW.SetCursorEnterCallback(_window, null);
        GLFW.SetMouseButtonCallback(_window, null);
        GLFW.SetScrollCallback(_window, null);
        GLFW.SetWindowFocusCallback(_window, null);
        GLFW.SetCharCallback(_window, null);
        GLFW.SetKeyCallback(_window, null);
        GC.KeepAlive(_callbacks);
    }

    private static byte Flag(KeyModifiers mods, KeyModifiers flag) => (byte)((mods & flag) != 0 ? 1 : 0);

    private static ImGuiKey Map(Keys key) => key switch
    {
        >= Keys.A and <= Keys.Z => ImGuiKey_A + (key - Keys.A),
        >= Keys.D0 and <= Keys.D9 => ImGuiKey_0 + (key - Keys.D0),
        >= Keys.F1 and <= Keys.F24 => ImGuiKey_F1 + (key - Keys.F1),
        >= Keys.KeyPad0 and <= Keys.KeyPadEqual => ImGuiKey_Keypad0 + (key - Keys.KeyPad0),
        Keys.Tab => ImGuiKey_Tab,
        Keys.Left => ImGuiKey_LeftArrow,
        Keys.Right => ImGuiKey_RightArrow,
        Keys.Up => ImGuiKey_UpArrow,
        Keys.Down => ImGuiKey_DownArrow,
        Keys.PageUp => ImGuiKey_PageUp,
        Keys.PageDown => ImGuiKey_PageDown,
        Keys.Home => ImGuiKey_Home,
        Keys.End => ImGuiKey_End,
        Keys.Insert => ImGuiKey_Insert,
        Keys.Delete => ImGuiKey_Delete,
        Keys.Backspace => ImGuiKey_Backspace,
        Keys.Space => ImGuiKey_Space,
        Keys.Enter => ImGuiKey_Enter,
        Keys.Escape => ImGuiKey_Escape,
        Keys.LeftControl => ImGuiKey_LeftCtrl,
        Keys.LeftShift => ImGuiKey_LeftShift,
        Keys.LeftAlt => ImGuiKey_LeftAlt,
        Keys.LeftSuper => ImGuiKey_LeftSuper,
        Keys.RightControl => ImGuiKey_RightCtrl,
        Keys.RightShift => ImGuiKey_RightShift,
        Keys.RightAlt => ImGuiKey_RightAlt,
        Keys.RightSuper => ImGuiKey_RightSuper,
        Keys.Menu => ImGuiKey_Menu,
        Keys.Apostrophe => ImGuiKey_Apostrophe,
        Keys.Comma => ImGuiKey_Comma,
        Keys.Minus => ImGuiKey_Minus,
        Keys.Period => ImGuiKey_Period,
        Keys.Slash => ImGuiKey_Slash,
        Keys.Semicolon => ImGuiKey_Semicolon,
        Keys.Equal => ImGuiKey_Equal,
        Keys.LeftBracket => ImGuiKey_LeftBracket,
        Keys.Backslash => ImGuiKey_Backslash,
        Keys.RightBracket => ImGuiKey_RightBracket,
        Keys.GraveAccent => ImGuiKey_GraveAccent,
        Keys.CapsLock => ImGuiKey_CapsLock,
        Keys.ScrollLock => ImGuiKey_ScrollLock,
        Keys.NumLock => ImGuiKey_NumLock,
        Keys.PrintScreen => ImGuiKey_PrintScreen,
        Keys.Pause => ImGuiKey_Pause,
        _ => ImGuiKey_None,
    };
}
