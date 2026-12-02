using ImGui4NET;

namespace ImGui4NET.Template.MultiPlatforms;

internal unsafe interface IRenderer : IDisposable
{
    GraphicsContext Graphics { get; }
    void NewFrame();
    void Render(ImDrawData* data, int width, int height, RenderOptions options, IApplication app);
    void WaitIdle();
}

internal readonly record struct RenderOptions(bool ClearColor);
