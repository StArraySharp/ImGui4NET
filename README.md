# ImGui4NET

**English** | [简体中文](docs/README.zh-CN.md)

Bare-metal .NET bindings for [Dear ImGui](https://github.com/ocornut/imgui), tracking `v1.93.1-docking`.

The bindings expose the native C++ API directly: structs are `unsafe` value
types with the exact native layout, and native imports use the mangled entry
points. Former variadic text APIs have managed formatting entry points backed
by fixed-signature imports; supplying format arguments can allocate.

## Getting started

```bash
dotnet add package ImGui4NET
dotnet add package ImGui4NET.Backend.Glfw       # platform backend
dotnet add package ImGui4NET.Backend.OpenGL3    # renderer backend
```

Native libraries for `win-x64`, `linux-x64`, `osx-x64`, `osx-arm64` and
`android-arm64` ship inside the packages under `runtimes/`. Every package
targets `net10.0`. The Direct3D and Win32 backends additionally ship a
`net10.0-windows` build, which is what a Windows-targeted project resolves;
the plain `net10.0` asset keeps them usable from a project that is not
Windows-specific. All packages are trim- and NativeAOT-compatible.

## Application template

The [.NET multi-renderer app template](samples/ImGui4NET.Template.MultiPlatforms/README.md)
includes a runnable desktop app for OpenGL 4.1, OpenGL ES 3.0 and Vulkan, plus
an optional Android project. See the template guide for platform requirements.

## Packages

| Package | Contents |
|---|---|
| `ImGui4NET` | Core Dear ImGui bindings plus the native `imgui` library |
| `ImGui4NET.Club` | Pure C# ports of the `ocornut/imgui_club` extensions: Memory Editor, Multi-Context Compositor, Threaded Rendering (no native library) |
| `ImGui4NET.Backend.OpenGL2` | OpenGL2 renderer backend |
| `ImGui4NET.Backend.OpenGL3` | OpenGL3 renderer backend |
| `ImGui4NET.Backend.DirectX9` | Direct3D 9 renderer backend |
| `ImGui4NET.Backend.DirectX11` | Direct3D 11 renderer backend |
| `ImGui4NET.Backend.DirectX12` | Direct3D 12 renderer backend |
| `ImGui4NET.Backend.Vulkan` | Vulkan renderer backend |
| `ImGui4NET.Backend.Win32` | Win32 platform backend |
| `ImGui4NET.Backend.Glfw` | GLFW platform backend |
| `ImGui4NET.Backend.Sdl2` | SDL2 platform backend |
| `ImGui4NET.Backend.Sdl3` | SDL3 platform backend |
| `ImGui4NET.Backend.SdlGpu3` | SDL3 GPU renderer backend |
| `ImGui4NET.Backend.Glut` | GLUT platform backend |
| `ImGui4NET.Backend.Metal` | Metal renderer backend (macOS) |
| `ImGui4NET.Backend.Metal4` | Metal 4 renderer backend (macOS 26+, Apple Silicon) |
| `ImGui4NET.Backend.OSX` | macOS/Cocoa platform backend |
| `ImGui4NET.Backend.Allegro5` | Allegro5 platform backend |
| `ImGui4NET.Backend.Android` | Android platform backend (arm64) |

Each backend package ships its own native library and depends only on the core
package, so an application pulls in exactly the backends it uses.

## Usage

```csharp
using ImGui4NET;
using ImGui4NET.Backend.OpenGL3;

unsafe
{
    ImGuiContext* ctx = ImGui.CreateContext();
    ImGui.SetCurrentContext(ctx);
    ImGui_ImplOpenGL3.Init("#version 330");
}
```

## Pointer parameters

Audited single-value pointers use managed `ref`, `in`, and `out` overloads
backed by private pointer imports. For example, use
`ImGui.Checkbox("Enabled", ref enabled)` for required state or
`ImGui.Begin("Window", ref open)` for a close button with state written back.
`ImGui.Begin("Window")` still opens a window without a close button, and
`ImGui.StyleColorsDark()` still updates the current style.

Optional read-only inputs preserve the native default, such as omitting a
clipping rectangle. Optional outputs, such as font-atlas bytes per pixel, can
be omitted. The wrappers pass null only where the native implementation
explicitly supports it. This is a breaking change for callers that previously
passed raw pointers for converted parameters. Arrays, handles, and buffers
retain their pointer signatures.

## Text formatting

Former `__arglist` methods take literal text, or C# composite formatting when
arguments are supplied: `ImGui.Text("Value: {0:F2}", value)`. Plain percent signs
and braces are safe in literal text. Native `printf` formats such as `%d` must be
migrated to `{0}`. See [docs/varargs.md](docs/varargs.md) for V variants and native
`va_list` escape hatches.

## Building from source

Requires the `imgui` and `imgui_club` submodules, bash, python3, the .NET SDK, and a C++17 compiler.

```bash
git submodule update --init --recursive
dotnet tool restore
./tools/fetch-deps.sh          # download Allegro/freeglut native libraries
./tools/generate.sh --native   # regenerate bindings and build desktop natives
dotnet build ImGui4NET.slnx
```

See [docs/build.md](docs/build.md) for the full pipeline, platform-specific
prerequisites, Android cross-compilation and troubleshooting.

## Documentation

- [docs/build.md](docs/build.md) — build pipeline, native compilation, troubleshooting ([中文](docs/build.zh-CN.md))
- [docs/CHANGELOG.md](docs/CHANGELOG.md) — release history
- [samples/ImGui4NET.Sample.OpenGL3](samples/ImGui4NET.Sample.OpenGL3/README.md) — a full dashboard built on the raw bindings, with screenshots ([中文](samples/ImGui4NET.Sample.OpenGL3/README.zh-CN.md))

## Sample

[samples/ImGui4NET.Sample.OpenGL3](samples/ImGui4NET.Sample.OpenGL3/README.md)
is a complete application: OpenTK window, custom-drawn dashboard, Microsoft
YaHei for CJK text, the `imgui_club` Memory Editor, and PNG screenshot capture.

```bash
dotnet run --project samples/ImGui4NET.Sample.OpenGL3
```

## License

MIT — see [LICENSE](LICENSE).

Dear ImGui and imgui_club are MIT licensed by Omar Cornut. Third-party
components (Silk.NET, freeglut, Allegro) are consumed as NuGet packages and keep
their own licenses.