using System.Runtime.InteropServices;
using Android.Runtime;
using Android.Views;
using Silk.NET.Core.Contexts;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using Result = Silk.NET.Vulkan.Result;

namespace ImGui4NET.Template.MultiPlatforms.AndroidHost;

internal sealed unsafe class AndroidWindow : IVulkanSurface, IDisposable
{
    public AndroidWindow(Surface surface)
    {
        Handle = ANativeWindow_fromSurface(JNIEnv.Handle, surface.Handle);
        GC.KeepAlive(surface);
        if (Handle == 0)
            throw new InvalidOperationException("Could not acquire the Android native window.");
    }

    private nint _vulkanLibrary;
    public nint Handle { get; private set; }

    public void SetBufferFormat(int format)
    {
        int result = ANativeWindow_setBuffersGeometry(Handle, 0, 0, format);
        if (result != 0)
            throw new InvalidOperationException($"Could not set the Android window buffer format: {result}.");
    }

    public string[] GetRequiredInstanceExtensions() => [KhrSurface.ExtensionName, KhrAndroidSurface.ExtensionName];

    public nint GetInstanceProcAddr()
    {
        if (_vulkanLibrary == 0 && !NativeLibrary.TryLoad("libvulkan.so", out _vulkanLibrary))
            throw new NotSupportedException("The Android Vulkan loader is not available.");
        return NativeLibrary.GetExport(_vulkanLibrary, "vkGetInstanceProcAddr");
    }

    public SurfaceKHR CreateSurface(Vk api, Instance instance)
    {
        using var extension = new KhrAndroidSurface(new LamdaNativeContext(name => (nint)api.GetInstanceProcAddr(instance, name)));
        AndroidSurfaceCreateInfoKHR info = new()
        {
            SType = StructureType.AndroidSurfaceCreateInfoKhr,
            Window = (nint*)Handle
        };
        Result result = extension.CreateAndroidSurface(instance, in info, null, out SurfaceKHR surface);
        if (result != Result.Success)
            throw new InvalidOperationException($"vkCreateAndroidSurfaceKHR failed: {result}.");
        return surface;
    }

    public void Dispose()
    {
        if (_vulkanLibrary != 0)
        {
            NativeLibrary.Free(_vulkanLibrary);
            _vulkanLibrary = 0;
        }
        if (Handle != 0)
        {
            ANativeWindow_release(Handle);
            Handle = 0;
        }
    }

    [DllImport("libandroid.so")]
    private static extern nint ANativeWindow_fromSurface(nint env, nint surface);

    [DllImport("libandroid.so")]
    private static extern int ANativeWindow_setBuffersGeometry(nint window, int width, int height, int format);

    [DllImport("libandroid.so")]
    private static extern void ANativeWindow_release(nint window);
}
