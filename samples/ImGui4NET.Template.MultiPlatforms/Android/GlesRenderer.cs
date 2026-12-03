using System.Runtime.InteropServices;
using ImGui4NET;
using ImGui4NET.Backend.OpenGL3;

namespace ImGui4NET.Template.MultiPlatforms.AndroidHost;

internal sealed unsafe class GlesRenderer : IRenderer
{
    private const string Egl = "libEGL.so";
    private const string Gles = "libGLESv2.so";
    private const int EglNone = 0x3038;
    private nint _display, _surface, _context;
    private bool _displayInitialized, _backendInitialized;

    public GlesRenderer(AndroidWindow window)
    {
        try
        {
            _display = eglGetDisplay(0);
            Check(_display != 0, "eglGetDisplay");
            Check(eglInitialize(_display, null, null) != 0, "eglInitialize");
            _displayInitialized = true;
            Check(eglBindAPI(0x30A0) != 0, "eglBindAPI(EGL_OPENGL_ES_API)");

            int* configAttributes = stackalloc int[]
            {
                0x3033, 0x0004, // EGL_SURFACE_TYPE, EGL_WINDOW_BIT
                0x3040, 0x0040, // EGL_RENDERABLE_TYPE, EGL_OPENGL_ES3_BIT
                0x3024, 8, 0x3023, 8, 0x3022, 8, 0x3021, 8, EglNone
            };
            nint config;
            int configCount;
            Check(eglChooseConfig(_display, configAttributes, &config, 1, &configCount) != 0, "eglChooseConfig");
            if (configCount == 0)
                throw new InvalidOperationException("No EGL window configuration supports OpenGL ES 3.0.");

            int format;
            Check(eglGetConfigAttrib(_display, config, 0x302E, &format) != 0, "eglGetConfigAttrib(EGL_NATIVE_VISUAL_ID)");
            window.SetBufferFormat(format);

            int* contextAttributes = stackalloc int[] { 0x3098, 3, EglNone }; // EGL_CONTEXT_CLIENT_VERSION
            _context = eglCreateContext(_display, config, 0, contextAttributes);
            Check(_context != 0, "eglCreateContext");
            _surface = eglCreateWindowSurface(_display, config, window.Handle, null);
            Check(_surface != 0, "eglCreateWindowSurface");
            Check(eglMakeCurrent(_display, _surface, _surface, _context) != 0, "eglMakeCurrent");
            Check(eglSwapInterval(_display, 1) != 0, "eglSwapInterval");

            if (ImGui_ImplOpenGL3.Init("#version 300 es") == 0)
                throw new InvalidOperationException("Could not initialize the ImGui OpenGL ES backend.");
            _backendInitialized = true;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public GraphicsContext Graphics => new(GraphicsBackend.OpenGlEs, GetOpenGlProcAddress: eglGetProcAddress);

    public void NewFrame() => ImGui_ImplOpenGL3.NewFrame();

    public void Render(ImDrawData* data, int width, int height, RenderOptions options, IApplication app)
    {
        glViewport(0, 0, width, height);
        if (options.ClearColor)
        {
            glClearColor(0.08f, 0.10f, 0.14f, 1f);
            glClear(0x00004000); // GL_COLOR_BUFFER_BIT
        }

        var frame = new RenderFrameContext(Graphics, width, height);
        app.DrawBeforeImGui(frame);
        if (data != null)
            ImGui_ImplOpenGL3.RenderDrawData(data);
        app.DrawAfterImGui(frame);
        Check(eglSwapBuffers(_display, _surface) != 0, "eglSwapBuffers");
    }

    public void WaitIdle() => glFinish();

    public void Dispose()
    {
        try
        {
            if (_backendInitialized)
            {
                _backendInitialized = false;
                ImGui_ImplOpenGL3.Shutdown();
            }
        }
        finally
        {
            if (_displayInitialized)
            {
                _displayInitialized = false;
                eglMakeCurrent(_display, 0, 0, 0);
                if (_surface != 0)
                    eglDestroySurface(_display, _surface);
                if (_context != 0)
                    eglDestroyContext(_display, _context);
                eglTerminate(_display);
            }
        }
    }

    private static void Check(bool success, string operation)
    {
        if (!success)
            throw new InvalidOperationException($"{operation} failed: EGL error 0x{eglGetError():X}.");
    }

    [DllImport(Egl)] private static extern nint eglGetDisplay(nint display);
    [DllImport(Egl)] private static extern uint eglInitialize(nint display, int* major, int* minor);
    [DllImport(Egl)] private static extern uint eglBindAPI(uint api);
    [DllImport(Egl)] private static extern uint eglChooseConfig(nint display, int* attributes, nint* configs, int size, int* count);
    [DllImport(Egl)] private static extern uint eglGetConfigAttrib(nint display, nint config, int attribute, int* value);
    [DllImport(Egl)] private static extern nint eglCreateContext(nint display, nint config, nint share, int* attributes);
    [DllImport(Egl)] private static extern nint eglCreateWindowSurface(nint display, nint config, nint window, int* attributes);
    [DllImport(Egl)] private static extern uint eglMakeCurrent(nint display, nint draw, nint read, nint context);
    [DllImport(Egl)] private static extern uint eglSwapInterval(nint display, int interval);
    [DllImport(Egl)] private static extern uint eglSwapBuffers(nint display, nint surface);
    [DllImport(Egl)] private static extern uint eglDestroySurface(nint display, nint surface);
    [DllImport(Egl)] private static extern uint eglDestroyContext(nint display, nint context);
    [DllImport(Egl)] private static extern uint eglTerminate(nint display);
    [DllImport(Egl)] private static extern int eglGetError();
    [DllImport(Egl)] private static extern nint eglGetProcAddress([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Gles)] private static extern void glViewport(int x, int y, int width, int height);
    [DllImport(Gles)] private static extern void glClearColor(float r, float g, float b, float a);
    [DllImport(Gles)] private static extern void glClear(uint mask);
    [DllImport(Gles)] private static extern void glFinish();
}
