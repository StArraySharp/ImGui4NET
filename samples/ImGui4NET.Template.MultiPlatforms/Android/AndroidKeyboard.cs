using System.Text;
using Android.Views;
using ImGui4NET;
using static ImGui4NET.ImGuiKey;

namespace ImGui4NET.Template.MultiPlatforms.AndroidHost;

internal static class AndroidKeyboard
{
    // Hardware keys only: no soft IME, dead-key composition, or ACTION_MULTIPLE text.
    public static uint TextCodepoint(KeyEvent e)
    {
        if (e.IsCtrlPressed || e.IsMetaPressed)
            return 0;
        int codepoint = e.UnicodeChar;
        return Rune.TryCreate(codepoint, out Rune rune) && !Rune.IsControl(rune) ? (uint)codepoint : 0;
    }

    public static ImGuiKey Map(Keycode key) => key switch
    {
        >= Keycode.A and <= Keycode.Z => ImGuiKey_A + (key - Keycode.A),
        >= Keycode.Num0 and <= Keycode.Num9 => ImGuiKey_0 + (key - Keycode.Num0),
        >= Keycode.F1 and <= Keycode.F12 => ImGuiKey_F1 + (key - Keycode.F1),
        >= Keycode.Numpad0 and <= Keycode.Numpad9 => ImGuiKey_Keypad0 + (key - Keycode.Numpad0),
        Keycode.Tab => ImGuiKey_Tab,
        Keycode.DpadLeft => ImGuiKey_LeftArrow,
        Keycode.DpadRight => ImGuiKey_RightArrow,
        Keycode.DpadUp => ImGuiKey_UpArrow,
        Keycode.DpadDown => ImGuiKey_DownArrow,
        Keycode.PageUp => ImGuiKey_PageUp,
        Keycode.PageDown => ImGuiKey_PageDown,
        Keycode.MoveHome => ImGuiKey_Home,
        Keycode.MoveEnd => ImGuiKey_End,
        Keycode.Insert => ImGuiKey_Insert,
        Keycode.ForwardDel => ImGuiKey_Delete,
        Keycode.Del => ImGuiKey_Backspace,
        Keycode.Space => ImGuiKey_Space,
        Keycode.Enter => ImGuiKey_Enter,
        Keycode.Escape => ImGuiKey_Escape,
        Keycode.CtrlLeft => ImGuiKey_LeftCtrl,
        Keycode.CtrlRight => ImGuiKey_RightCtrl,
        Keycode.ShiftLeft => ImGuiKey_LeftShift,
        Keycode.ShiftRight => ImGuiKey_RightShift,
        Keycode.AltLeft => ImGuiKey_LeftAlt,
        Keycode.AltRight => ImGuiKey_RightAlt,
        Keycode.MetaLeft => ImGuiKey_LeftSuper,
        Keycode.MetaRight => ImGuiKey_RightSuper,
        Keycode.Apostrophe => ImGuiKey_Apostrophe,
        Keycode.Comma => ImGuiKey_Comma,
        Keycode.Minus => ImGuiKey_Minus,
        Keycode.Period => ImGuiKey_Period,
        Keycode.Slash => ImGuiKey_Slash,
        Keycode.Semicolon => ImGuiKey_Semicolon,
        Keycode.Equals => ImGuiKey_Equal,
        Keycode.LeftBracket => ImGuiKey_LeftBracket,
        Keycode.Backslash => ImGuiKey_Backslash,
        Keycode.RightBracket => ImGuiKey_RightBracket,
        Keycode.Grave => ImGuiKey_GraveAccent,
        Keycode.CapsLock => ImGuiKey_CapsLock,
        Keycode.ScrollLock => ImGuiKey_ScrollLock,
        Keycode.NumLock => ImGuiKey_NumLock,
        Keycode.Sysrq => ImGuiKey_PrintScreen,
        Keycode.Break => ImGuiKey_Pause,
        Keycode.NumpadDot => ImGuiKey_KeypadDecimal,
        Keycode.NumpadDivide => ImGuiKey_KeypadDivide,
        Keycode.NumpadMultiply => ImGuiKey_KeypadMultiply,
        Keycode.NumpadSubtract => ImGuiKey_KeypadSubtract,
        Keycode.NumpadAdd => ImGuiKey_KeypadAdd,
        Keycode.NumpadEnter => ImGuiKey_KeypadEnter,
        Keycode.NumpadEquals => ImGuiKey_KeypadEqual,
        _ => ImGuiKey_None,
    };
}
