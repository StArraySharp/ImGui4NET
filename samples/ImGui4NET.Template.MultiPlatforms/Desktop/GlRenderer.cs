using ImGui4NET;
using ImGui4NET.Backend.OpenGL3;
using OpenTK.Windowing.GraphicsLibraryFramework;
using DesktopGl = OpenTK.Graphics.OpenGL4;
using EsGl = OpenTK.Graphics.ES30;

namespace ImGui4NET.Template.MultiPlatforms;

internal sealed unsafe class GlRenderer : IRenderer
{
    private readonly Window* _window;
    private readonly bool _es;

    public GlRenderer(Window* window, bool es)
    {
        _window = window;
        _es = es;
        GLFW.MakeContextCurrent(window);
        GLFW.SwapInterval(1);
        if (es)
            EsGl.GL.LoadBindings(new GLFWBindingsContext());
        else
            DesktopGl.GL.LoadBindings(new GLFWBindingsContext());

        if (ImGui_ImplOpenGL3.Init(es ? "#version 300 es" : "#version 410 core") == 0)
            throw new InvalidOperationException("Dear ImGui could not initialize the OpenGL renderer.");
    }

    public GraphicsContext Graphics => new(_es ? GraphicsBackend.OpenGlEs : GraphicsBackend.OpenGl,
        GetOpenGlProcAddress: GLFW.GetProcAddress);

    public void NewFrame() => ImGui_ImplOpenGL3.NewFrame();

    public void Render(ImDrawData* data, int width, int height, RenderOptions options, IApplication app)
    {
        if (_es)
        {
            EsGl.GL.Viewport(0, 0, width, height);
            if (options.ClearColor)
            {
                EsGl.GL.ClearColor(0.09f, 0.10f, 0.13f, 1);
                EsGl.GL.Clear(EsGl.ClearBufferMask.ColorBufferBit);
            }
        }
        else
        {
            DesktopGl.GL.Viewport(0, 0, width, height);
            if (options.ClearColor)
            {
                DesktopGl.GL.ClearColor(0.09f, 0.10f, 0.13f, 1);
                DesktopGl.GL.Clear(DesktopGl.ClearBufferMask.ColorBufferBit);
            }
        }

        var frame = new RenderFrameContext(Graphics, width, height);
        app.DrawBeforeImGui(frame);
        if (data != null)
            ImGui_ImplOpenGL3.RenderDrawData(data);
        app.DrawAfterImGui(frame);
        GLFW.SwapBuffers(_window);
    }

    public void WaitIdle()
    {
        if (_es)
            EsGl.GL.Finish();
        else
            DesktopGl.GL.Finish();
    }

    public void Dispose() => ImGui_ImplOpenGL3.Shutdown();
}
