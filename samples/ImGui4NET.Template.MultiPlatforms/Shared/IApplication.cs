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
