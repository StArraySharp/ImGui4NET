using System.Text;
using Android.Content;
using Android.Views;
using ImGui4NET;
using ImGui4NET.Backend.Android;
using static ImGui4NET.ImGuiKey;

namespace ImGui4NET.Template.MultiPlatforms.AndroidHost;

internal sealed unsafe class RenderSession : IDisposable
{
    private readonly AndroidWindow _window;
    private ImGuiContext* _context;
    private bool _platformInitialized;
    private ApplicationRenderer? _renderer;
    private AndroidClipboard? _clipboard;

    public RenderSession(Context platformContext, Surface surface, string backend, int width, int height, float density, IApplication app)
    {
        _window = new AndroidWindow(surface);
        try
        {
            _context = ImGui.CreateContext();
            if (_context == null)
                throw new InvalidOperationException("Could not create the ImGui context.");
            ImGui.SetCurrentContext(_context);
            ImGui.StyleColorsDark();
            ImGui.GetIO()->IniFilename = null;
            ImGui.GetIO()->ConfigFlags |= (int)ImGuiConfigFlags.ImGuiConfigFlags_IsTouchScreen;
            ImGuiStyle* style = ImGui.GetStyle();
            ImGuiStyle.ScaleAllSizes(style, density);
            style->FontScaleMain = density;

            if (ImGui_ImplAndroid.Init((ANativeWindow*)_window.Handle) == 0)
                throw new InvalidOperationException("Could not initialize the ImGui Android backend.");
            _platformInitialized = true;
            _clipboard = new AndroidClipboard(platformContext);
            _renderer = new ApplicationRenderer(backend == "vulkan"
                ? new VulkanRenderer(_window, width, height) : new GlesRenderer(_window), app);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Render(int width, int height)
    {
        ImGui.SetCurrentContext(_context);
        ImGui_ImplAndroid.NewFrame();
        ImGuiIO* io = ImGui.GetIO();
        if (io->DisplaySize.x <= 0 || io->DisplaySize.y <= 0)
            return;

        _renderer!.Render(io->DeltaTime, width, height);
    }

    private ImGuiInputTextState* ActiveEditor => _context->ActiveId != 0 && _context->ActiveId == _context->InputTextState.ID
        ? &_context->InputTextState : null;

    public TextEditorState GetTextEditor()
    {
        ImGuiInputTextState* state = ActiveEditor;
        if (state == null)
            return default;
        ImGuiPlatformImeData ime = _context->PlatformImeData;
        return new TextEditorState(state->ID, ImGuiInputTextState.GetSelectionStart(state), ImGuiInputTextState.GetSelectionEnd(state),
            HasFlag(state, ImGuiInputTextFlags.ImGuiInputTextFlags_ReadOnly),
            HasFlag(state, ImGuiInputTextFlags.ImGuiInputTextFlags_Password),
            (state->Flags & (int)ImGuiInputTextFlagsPrivate.ImGuiInputTextFlags_Multiline) != 0,
            (int)ime.InputPos.x, (int)ime.InputPos.y, Math.Max(1, (int)ime.InputLineHeight));
    }

    public void SelectWord()
    {
        ImGuiInputTextState* state = ActiveEditor;
        if (state == null || HasFlag(state, ImGuiInputTextFlags.ImGuiInputTextFlags_Password) || state->TextLen <= 0)
            return;
        if (HasFlag(state, ImGuiInputTextFlags.ImGuiInputTextFlags_ReadOnly))
        {
            ImGuiInputTextState.SelectAll(state);
            return;
        }

        var text = new ReadOnlySpan<byte>(state->TextA.Data, state->TextLen);
        int cursor = Math.Clamp(ImGuiInputTextState.GetCursorPos(state), 0, text.Length);
        int start = cursor == text.Length ? PreviousRune(text, cursor) : cursor;
        Rune.DecodeFromUtf8(text[start..], out Rune current, out int length);
        int end = start + length;
        if (IsWord(current))
        {
            while (start > 0)
            {
                int previous = PreviousRune(text, start);
                Rune.DecodeFromUtf8(text[previous..], out Rune rune, out _);
                if (!IsWord(rune))
                    break;
                start = previous;
            }
            while (end < text.Length)
            {
                Rune.DecodeFromUtf8(text[end..], out Rune rune, out int count);
                if (!IsWord(rune))
                    break;
                end += count;
            }
        }
        ImGuiInputTextState.SetSelection(state, start, end);
        state->CursorFollow = 1;
    }

    private static int PreviousRune(ReadOnlySpan<byte> text, int index)
    {
        while (--index > 0 && (text[index] & 0xC0) == 0x80) { }
        return index;
    }

    private static bool IsWord(Rune rune) => Rune.IsLetterOrDigit(rune) || rune.Value == '_';
    private static bool HasFlag(ImGuiInputTextState* state, ImGuiInputTextFlags flag) => (state->Flags & (int)flag) != 0;

    public void TextShortcut(uint editorId, ImGuiKey key)
    {
        if (ActiveEditor is not null && ActiveEditor->ID == editorId)
        {
            ImGui.SetCurrentContext(_context);
            ImGuiIO* io = ImGui.GetIO();
            bool ctrlAlreadyDown = io->KeyCtrl != 0;
            if (!ctrlAlreadyDown)
                ImGuiIO.AddKeyEvent(io, ImGuiMod_Ctrl, 1);
            ImGuiIO.AddKeyEvent(io, key, 1);
            ImGuiIO.AddKeyEvent(io, key, 0);
            if (!ctrlAlreadyDown)
                ImGuiIO.AddKeyEvent(io, ImGuiMod_Ctrl, 0);
        }
    }

    public void Touch(float x, float y, bool? down)
    {
        ImGui.SetCurrentContext(_context);
        ImGuiIO* io = ImGui.GetIO();
        ImGuiIO.AddMouseSourceEvent(io, ImGuiMouseSource.ImGuiMouseSource_TouchScreen);
        ImGuiIO.AddMousePosEvent(io, x, y);
        if (down is bool pressed)
            ImGuiIO.AddMouseButtonEvent(io, 0, pressed ? (byte)1 : (byte)0);
    }

    public void CancelTouch()
    {
        ImGui.SetCurrentContext(_context);
        ImGuiIO* io = ImGui.GetIO();
        ImGuiIO.AddMousePosEvent(io, -float.MaxValue, -float.MaxValue);
        ImGuiIO.AddMouseButtonEvent(io, 0, 0);
    }

    public void KeyModifiers(bool ctrl, bool shift, bool alt, bool super)
    {
        ImGui.SetCurrentContext(_context);
        ImGuiIO* io = ImGui.GetIO();
        ImGuiIO.AddKeyEvent(io, ImGuiMod_Ctrl, (byte)(ctrl ? 1 : 0));
        ImGuiIO.AddKeyEvent(io, ImGuiMod_Shift, (byte)(shift ? 1 : 0));
        ImGuiIO.AddKeyEvent(io, ImGuiMod_Alt, (byte)(alt ? 1 : 0));
        ImGuiIO.AddKeyEvent(io, ImGuiMod_Super, (byte)(super ? 1 : 0));
    }

    public void Key(ImGuiKey key, bool down)
    {
        ImGui.SetCurrentContext(_context);
        ImGuiIO.AddKeyEvent(ImGui.GetIO(), key, (byte)(down ? 1 : 0));
    }

    public void TextInput(uint codepoint)
    {
        ImGui.SetCurrentContext(_context);
        ImGuiIO.AddInputCharacter(ImGui.GetIO(), codepoint);
    }

    public void Scroll(float pointerX, float pointerY, float x, float y)
    {
        ImGui.SetCurrentContext(_context);
        ImGuiIO* io = ImGui.GetIO();
        ImGuiIO.AddMouseSourceEvent(io, ImGuiMouseSource.ImGuiMouseSource_Mouse);
        ImGuiIO.AddMousePosEvent(io, pointerX, pointerY);
        ImGuiIO.AddMouseWheelEvent(io, x, y);
    }

    public void Dispose()
    {
        try
        {
            if (_context == null)
                return;
            ImGui.SetCurrentContext(_context);
            try
            {
                _renderer?.Dispose();
            }
            finally
            {
                try
                {
                    if (_platformInitialized)
                        ImGui_ImplAndroid.Shutdown();
                }
                finally
                {
                    ImGui.DestroyContext(_context);
                    _context = null;
                }
            }
        }
        finally
        {
            try { _clipboard?.Dispose(); }
            finally { _window.Dispose(); }
        }
    }
}
