using Silk.NET.Vulkan;

namespace ImGui4NET.Template.MultiPlatforms;

internal enum GraphicsBackend { OpenGl, OpenGlEs, Vulkan }

internal readonly record struct GraphicsContext(GraphicsBackend Backend, VulkanDeviceContext? Vulkan = null,
    Func<string, nint>? GetOpenGlProcAddress = null);

internal readonly record struct VulkanDeviceContext(Vk Api, Instance Instance, PhysicalDevice PhysicalDevice,
    Device Device, Queue GraphicsQueue, uint GraphicsQueueFamily);

internal readonly record struct RenderFrameContext(GraphicsContext Graphics, int Width, int Height,
    VulkanFrameContext? Vulkan = null);

internal readonly record struct VulkanFrameContext(CommandBuffer CommandBuffer, RenderPass RenderPass,
    Framebuffer Framebuffer, Format ColorFormat, uint ImageIndex);
