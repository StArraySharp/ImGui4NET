using ImGui4NET;

namespace ImGui4NET.Template.MultiPlatforms;

internal interface IApplication : IDisposable
{
    void Create();
    void Resize(int width, int height);
    void GraphicsCreated(in GraphicsContext context);
    void GraphicsDisposing(in GraphicsContext context);
    RenderOptions BeginRender();
    void Render(double deltaSeconds);
    unsafe ImDrawData* EndRender();
    void DrawBeforeImGui(in RenderFrameContext context);
    void DrawAfterImGui(in RenderFrameContext context);
    void KeyDown(ImGuiKey key);
    void KeyUp(ImGuiKey key);
    void TextInput(uint codepoint);
    void PointerDown(int button, float x, float y);
    void PointerMove(float x, float y);
    void PointerUp(int button, float x, float y);
    void PointerCancel();
    void Scroll(float x, float y);
}

internal sealed class SimpleApplication : IApplication
{
    public void Create() { }

    public void Resize(int width, int height) { }

    public void GraphicsCreated(in GraphicsContext context) { }
    public void GraphicsDisposing(in GraphicsContext context) { }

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

    public void DrawBeforeImGui(in RenderFrameContext context) { }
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
