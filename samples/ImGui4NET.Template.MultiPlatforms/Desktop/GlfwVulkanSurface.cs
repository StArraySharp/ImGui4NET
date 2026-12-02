using OpenTK.Windowing.GraphicsLibraryFramework;
using Silk.NET.Vulkan;

namespace ImGui4NET.Template.MultiPlatforms;

internal sealed unsafe class GlfwVulkanSurface(Window* window) : IVulkanSurface
{
    public nint GetInstanceProcAddr() => GLFW.GetInstanceProcAddress(default, "vkGetInstanceProcAddr");

    public string[] GetRequiredInstanceExtensions()
    {
        if (!GLFW.VulkanSupported())
            throw new NotSupportedException("GLFW could not find a Vulkan loader or ICD. On macOS, install the Vulkan loader and MoltenVK.");

        var extensions = GLFW.GetRequiredInstanceExtensions();
        if (extensions is null || extensions.Length == 0)
            throw new NotSupportedException("GLFW could not find the Vulkan extensions needed to present to this display.");
        return extensions;
    }

    public SurfaceKHR CreateSurface(Vk api, Instance instance)
    {
        Result result = (Result)GLFW.CreateWindowSurface(new VkHandle(instance.Handle), window, null, out VkHandle surface);
        if (result != Result.Success)
            throw new InvalidOperationException($"Could not create a Vulkan window surface: {result}.");
        return new SurfaceKHR((ulong)(nuint)surface.Handle);
    }
}
