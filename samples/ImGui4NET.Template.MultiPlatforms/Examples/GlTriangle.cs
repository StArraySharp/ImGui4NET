using System.Text;

namespace ImGui4NET.Template.MultiPlatforms;

internal sealed unsafe class GlTriangle : IDisposable
{
    private const uint VertexShader = 0x8B31, FragmentShader = 0x8B30, CompileStatus = 0x8B81, LinkStatus = 0x8B82;
    private const uint CurrentProgram = 0x8B8D, VertexArrayBinding = 0x85B5, Triangles = 0x0004;

    private const string VertexSource = """
        out vec3 color;
        void main() {
            vec2 positions[3] = vec2[](vec2(-0.65, -0.65), vec2(0.65, -0.65), vec2(0.0, 0.7));
            vec3 colors[3] = vec3[](vec3(1, 0.2, 0.2), vec3(0.2, 1, 0.2), vec3(0.2, 0.4, 1));
            gl_Position = vec4(positions[gl_VertexID], 0.0, 1.0);
            color = colors[gl_VertexID];
        }
        """;
    private const string FragmentSource = """
        in vec3 color;
        out vec4 fragment;
        void main() { fragment = vec4(color, 1.0); }
        """;

    private readonly delegate* unmanaged<uint, int*, void> _getInteger;
    private readonly delegate* unmanaged<uint, void> _useProgram, _deleteProgram, _bindVertexArray;
    private readonly delegate* unmanaged<int, uint*, void> _deleteVertexArrays;
    private readonly delegate* unmanaged<uint, int, int, void> _drawArrays;
    private uint _program, _vao;

    public GlTriangle(in GraphicsContext context)
    {
        var getProc = context.GetOpenGlProcAddress ?? throw new InvalidOperationException("No OpenGL function loader is available.");
        nint Load(string name)
        {
            nint address = getProc(name);
            return address != 0 ? address : throw new InvalidOperationException($"Missing OpenGL function {name}.");
        }

        _getInteger = (delegate* unmanaged<uint, int*, void>)Load("glGetIntegerv");
        _useProgram = (delegate* unmanaged<uint, void>)Load("glUseProgram");
        _deleteProgram = (delegate* unmanaged<uint, void>)Load("glDeleteProgram");
        _bindVertexArray = (delegate* unmanaged<uint, void>)Load("glBindVertexArray");
        _deleteVertexArrays = (delegate* unmanaged<int, uint*, void>)Load("glDeleteVertexArrays");
        _drawArrays = (delegate* unmanaged<uint, int, int, void>)Load("glDrawArrays");
        var createShader = (delegate* unmanaged<uint, uint>)Load("glCreateShader");
        var shaderSource = (delegate* unmanaged<uint, int, byte**, int*, void>)Load("glShaderSource");
        var compileShader = (delegate* unmanaged<uint, void>)Load("glCompileShader");
        var getShader = (delegate* unmanaged<uint, uint, int*, void>)Load("glGetShaderiv");
        var shaderLog = (delegate* unmanaged<uint, int, int*, byte*, void>)Load("glGetShaderInfoLog");
        var deleteShader = (delegate* unmanaged<uint, void>)Load("glDeleteShader");
        var createProgram = (delegate* unmanaged<uint>)Load("glCreateProgram");
        var attachShader = (delegate* unmanaged<uint, uint, void>)Load("glAttachShader");
        var linkProgram = (delegate* unmanaged<uint, void>)Load("glLinkProgram");
        var getProgram = (delegate* unmanaged<uint, uint, int*, void>)Load("glGetProgramiv");
        var programLog = (delegate* unmanaged<uint, int, int*, byte*, void>)Load("glGetProgramInfoLog");
        var genVertexArrays = (delegate* unmanaged<int, uint*, void>)Load("glGenVertexArrays");
        string prefix = context.Backend == GraphicsBackend.OpenGlEs ? "#version 300 es\nprecision highp float;\n" : "#version 410 core\n";

        uint vertex = 0, fragment = 0;
        try
        {
            vertex = Compile(VertexShader, VertexSource);
            fragment = Compile(FragmentShader, FragmentSource);
            _program = createProgram();
            if (_program == 0)
                throw new InvalidOperationException("Could not create the triangle's OpenGL program.");
            attachShader(_program, vertex);
            attachShader(_program, fragment);
            linkProgram(_program);
            CheckStatus(_program, LinkStatus, getProgram, programLog);
            uint vao = 0;
            genVertexArrays(1, &vao);
            _vao = vao != 0 ? vao : throw new InvalidOperationException("Could not create the triangle's vertex array.");
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            if (fragment != 0) deleteShader(fragment);
            if (vertex != 0) deleteShader(vertex);
        }

        uint Compile(uint type, string source)
        {
            uint shader = createShader(type);
            if (shader == 0)
                throw new InvalidOperationException("Could not create an OpenGL shader.");
            try
            {
                byte[] utf8 = Encoding.UTF8.GetBytes(prefix + source);
                fixed (byte* sourcePtr = utf8)
                {
                    byte* code = sourcePtr;
                    int length = utf8.Length;
                    shaderSource(shader, 1, &code, &length);
                }
                compileShader(shader);
                CheckStatus(shader, CompileStatus, getShader, shaderLog);
                return shader;
            }
            catch
            {
                deleteShader(shader);
                throw;
            }
        }
    }

    public void Draw()
    {
        // The ImGui backend and other scene draws share this context.
        int previousProgram, previousVao;
        _getInteger(CurrentProgram, &previousProgram);
        _getInteger(VertexArrayBinding, &previousVao);
        _useProgram(_program);
        _bindVertexArray(_vao);
        _drawArrays(Triangles, 0, 3);
        _bindVertexArray((uint)previousVao);
        _useProgram((uint)previousProgram);
    }

    public void Dispose()
    {
        if (_vao != 0)
        {
            uint vao = _vao;
            _deleteVertexArrays(1, &vao);
            _vao = 0;
        }
        if (_program != 0)
        {
            _deleteProgram(_program);
            _program = 0;
        }
    }

    private static void CheckStatus(uint handle, uint status,
        delegate* unmanaged<uint, uint, int*, void> getStatus, delegate* unmanaged<uint, int, int*, byte*, void> getLog)
    {
        int ok;
        getStatus(handle, status, &ok);
        if (ok != 0)
            return;
        int written = 0;
        byte* log = stackalloc byte[1024];
        getLog(handle, 1024, &written, log);
        throw new InvalidOperationException("Could not build the OpenGL triangle shader: " +
            Encoding.UTF8.GetString(new ReadOnlySpan<byte>(log, written)));
    }
}
