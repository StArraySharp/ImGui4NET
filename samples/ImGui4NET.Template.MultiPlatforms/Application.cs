using ImGui4NET;

namespace ImGui4NET.Template.MultiPlatforms;

internal sealed class SimpleApplication : IApplication
{
    private static readonly bool EnableTriangle = false;
    private GlTriangle? _glTriangle;
    private VulkanTriangle? _vulkanTriangle;

    public void Create() { }

    public void Resize(int width, int height) { }

    public void GraphicsCreated(in GraphicsContext context)
    {
        if (!EnableTriangle)
            return;
        if (context.Vulkan is { } device)
            _vulkanTriangle = new VulkanTriangle(device);
        else
            _glTriangle = new GlTriangle(context);
    }

    public void GraphicsDisposing(in GraphicsContext context)
    {
        _glTriangle?.Dispose();
        _glTriangle = null;
        _vulkanTriangle?.Dispose();
        _vulkanTriangle = null;
    }

    public RenderOptions BeginRender()
    {
        ImGui.NewFrame();
        return new RenderOptions(ClearColor: true);
    }

    public void Render(double deltaSeconds) => ImGui.ShowDemoWindow();

    public unsafe ImDrawData* EndRender()
    {
        ImGui.Render();
        return ImGui.GetDrawData();
    }

    public void DrawBeforeImGui(in RenderFrameContext context)
    {
        _glTriangle?.Draw();
        _vulkanTriangle?.Draw(context);
    }
    public void DrawAfterImGui(in RenderFrameContext context) { }

    public void KeyDown(ImGuiKey key) { }
    public void KeyUp(ImGuiKey key) { }
    public void TextInput(uint codepoint) { }

    public void PointerDown(int button, float x, float y) { }
    public void PointerMove(float x, float y) { }
    public void PointerUp(int button, float x, float y) { }
    public void PointerCancel() { }
    public void Scroll(float x, float y) { }

    public void Dispose() { }
}
