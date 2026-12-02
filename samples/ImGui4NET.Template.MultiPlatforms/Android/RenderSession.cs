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

    public RenderSession(Surface surface, string backend, int width, int height, float density, IApplication app)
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
            _window.Dispose();
        }
    }
}
