using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ImGui4NET;
using ImGui4NET.Backend.Vulkan;
using Silk.NET.Core.Contexts;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using ImageView = Silk.NET.Vulkan.ImageView;
using Result = Silk.NET.Vulkan.Result;
using Semaphore = Silk.NET.Vulkan.Semaphore;

namespace ImGui4NET.Template.MultiPlatforms;

internal interface IVulkanSurface
{
    string[] GetRequiredInstanceExtensions();

    // Ownership transfers to the renderer. The native window must outlive it.
    SurfaceKHR CreateSurface(Vk api, Instance instance);

    // A platform that already loaded Vulkan can supply its vkGetInstanceProcAddr.
    nint GetInstanceProcAddr() => 0;
}

internal sealed unsafe class VulkanRenderer : IRenderer
{
    private const string PortabilityEnumeration = "VK_KHR_portability_enumeration";
    private const string PortabilitySubset = "VK_KHR_portability_subset";
    private const string PhysicalDeviceProperties2 = "VK_KHR_get_physical_device_properties2";
    private const uint BackendMinImageCount = 2;
    private const ulong AcquireTimeoutNanoseconds = 100_000_000;

    [ThreadStatic] private static Result _backendError;

    private readonly Vk _vk;
    private KhrSurface? _surfaceApi;
    private KhrSwapchain? _swapchainApi;
    private Instance _instance;
    private SurfaceKHR _surface;
    private PhysicalDevice _physicalDevice;
    private Device _device;
    private Queue _graphicsQueue, _presentQueue;
    private uint _graphicsFamily, _presentFamily;
    private CommandPool _commandPool;
    private CommandBuffer _commandBuffer;
    private Fence _submissionFence;
    private Semaphore _imageAvailable;
    private SwapchainKHR _swapchain;
    private RenderPass _renderPass, _discardRenderPass;
    private Format _renderFormat;
    private Extent2D _extent;
    private SwapchainImage[] _images = [];
    private int _requestedWidth, _requestedHeight;
    private bool _rebuild, _backendInitialized, _disposed, _faulted;

    private struct SwapchainImage
    {
        public ImageView View;
        public Framebuffer Framebuffer;
        public Semaphore RenderFinished;
    }

    public GraphicsContext Graphics { get; }

    public VulkanRenderer(IVulkanSurface surface, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(surface);
        nint proc = surface.GetInstanceProcAddr();
        _vk = proc == 0 ? Vk.GetApi() : new Vk(new LamdaNativeContext(name =>
            name == "vkGetInstanceProcAddr" ? proc : (nint)_vk!.GetInstanceProcAddr(_instance, name)));

        try
        {
            bool properties2 = CreateInstance(surface.GetRequiredInstanceExtensions());
            _surfaceApi = new KhrSurface(new LamdaNativeContext(name => (nint)_vk.GetInstanceProcAddr(_instance, name)));
            _surface = surface.CreateSurface(_vk, _instance);
            if (_surface.Handle == 0)
                throw new InvalidOperationException("The platform did not create a Vulkan surface.");

            CreateDevice(properties2);
            Graphics = new GraphicsContext(GraphicsBackend.Vulkan,
                new VulkanDeviceContext(_vk, _instance, _physicalDevice, _device, _graphicsQueue, _graphicsFamily));
            CreateSubmissionResources();
            RebuildSwapchain(width, height);
            if (_renderPass.Handle == 0)
                CreateRenderPasses(ChooseSurfaceFormat().Format);
            InitializeBackend();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private bool CreateInstance(string[] requiredExtensions)
    {
        var extensions = new HashSet<string>(requiredExtensions, StringComparer.Ordinal);
        bool portability = _vk.IsInstanceExtensionPresent(PortabilityEnumeration);
        bool properties2 = _vk.IsInstanceExtensionPresent(PhysicalDeviceProperties2);
        if (OperatingSystem.IsMacOS() && (!portability || !properties2))
            throw new InvalidOperationException("Vulkan portability extensions are missing. Install a Vulkan SDK loader with MoltenVK.");
        if (portability)
            extensions.Add(PortabilityEnumeration);
        if (properties2)
            extensions.Add(PhysicalDeviceProperties2);

        string[] names = [.. extensions];
        nint nativeNames = SilkMarshal.StringArrayToPtr(names, NativeStringEncoding.UTF8);
        try
        {
            var application = new ApplicationInfo { SType = StructureType.ApplicationInfo, ApiVersion = Vk.Version10 };
            var info = new InstanceCreateInfo
            {
                SType = StructureType.InstanceCreateInfo,
                PApplicationInfo = &application,
                Flags = portability ? InstanceCreateFlags.EnumeratePortabilityBitKhr : 0,
                EnabledExtensionCount = (uint)names.Length,
                PpEnabledExtensionNames = (byte**)nativeNames
            };
            Check(_vk.CreateInstance(&info, null, out _instance), "vkCreateInstance");
        }
        finally
        {
            SilkMarshal.Free(nativeNames);
        }
        _vk.CurrentInstance = _instance;
        return properties2;
    }

    private void CreateDevice(bool properties2)
    {
        string[]? enabledExtensions = null;
        foreach (PhysicalDevice physical in Enumerate<PhysicalDevice>(
                     (count, items) => _vk.EnumeratePhysicalDevices(_instance, count, items), "vkEnumeratePhysicalDevices"))
        {
            bool swapchain = false, portability = false;
            foreach (ExtensionProperties extension in Enumerate<ExtensionProperties>(
                         (count, items) => _vk.EnumerateDeviceExtensionProperties(physical, (byte*)null, count, items),
                         "vkEnumerateDeviceExtensionProperties"))
            {
                string? name = Marshal.PtrToStringUTF8((nint)extension.ExtensionName);
                swapchain |= name == KhrSwapchain.ExtensionName;
                portability |= name == PortabilitySubset;
            }
            if (!swapchain || (portability && !properties2) || !FindQueueFamilies(physical, out uint graphics, out uint present))
                continue;

            Check(_surfaceApi!.GetPhysicalDeviceSurfaceCapabilities(physical, _surface, out var capabilities),
                "vkGetPhysicalDeviceSurfaceCapabilitiesKHR");
            if ((capabilities.SupportedUsageFlags & ImageUsageFlags.ColorAttachmentBit) == 0 ||
                ReadSurfaceFormats(physical).Length == 0)
                continue;

            _physicalDevice = physical;
            _graphicsFamily = graphics;
            _presentFamily = present;
            enabledExtensions = portability ? [KhrSwapchain.ExtensionName, PortabilitySubset] : [KhrSwapchain.ExtensionName];
            break;
        }
        if (enabledExtensions is null)
            throw new InvalidOperationException("No Vulkan device supports graphics and presentation to this surface. On macOS, check the MoltenVK installation.");

        float priority = 1f;
        DeviceQueueCreateInfo* queues = stackalloc DeviceQueueCreateInfo[2];
        queues[0] = new DeviceQueueCreateInfo
        {
            SType = StructureType.DeviceQueueCreateInfo,
            QueueFamilyIndex = _graphicsFamily,
            QueueCount = 1,
            PQueuePriorities = &priority
        };
        queues[1] = queues[0];
        queues[1].QueueFamilyIndex = _presentFamily;

        nint names = SilkMarshal.StringArrayToPtr(enabledExtensions, NativeStringEncoding.UTF8);
        try
        {
            var info = new DeviceCreateInfo
            {
                SType = StructureType.DeviceCreateInfo,
                QueueCreateInfoCount = _graphicsFamily == _presentFamily ? 1u : 2u,
                PQueueCreateInfos = queues,
                EnabledExtensionCount = (uint)enabledExtensions.Length,
                PpEnabledExtensionNames = (byte**)names
            };
            Check(_vk.CreateDevice(_physicalDevice, &info, null, out _device), "vkCreateDevice");
        }
        finally
        {
            SilkMarshal.Free(names);
        }
        _vk.CurrentDevice = _device;
        _swapchainApi = new KhrSwapchain(new LamdaNativeContext(name => (nint)_vk.GetDeviceProcAddr(_device, name)));
        _vk.GetDeviceQueue(_device, _graphicsFamily, 0, out _graphicsQueue);
        _vk.GetDeviceQueue(_device, _presentFamily, 0, out _presentQueue);
    }

    private bool FindQueueFamilies(PhysicalDevice physical, out uint graphics, out uint present)
    {
        uint count = 0;
        _vk.GetPhysicalDeviceQueueFamilyProperties(physical, &count, null);
        var families = new QueueFamilyProperties[count];
        fixed (QueueFamilyProperties* items = families)
            _vk.GetPhysicalDeviceQueueFamilyProperties(physical, &count, items);

        graphics = present = uint.MaxValue;
        for (uint i = 0; i < count; i++)
        {
            if (families[i].QueueCount == 0)
                continue;
            bool hasGraphics = (families[i].QueueFlags & QueueFlags.GraphicsBit) != 0;
            Check(_surfaceApi!.GetPhysicalDeviceSurfaceSupport(physical, i, _surface, out var hasPresent),
                "vkGetPhysicalDeviceSurfaceSupportKHR");
            if (hasGraphics && hasPresent)
            {
                graphics = present = i;
                return true;
            }
            if (hasGraphics && graphics == uint.MaxValue)
                graphics = i;
            if (hasPresent && present == uint.MaxValue)
                present = i;
        }
        return graphics != uint.MaxValue && present != uint.MaxValue;
    }

    private void CreateSubmissionResources()
    {
        var pool = new CommandPoolCreateInfo { SType = StructureType.CommandPoolCreateInfo, QueueFamilyIndex = _graphicsFamily };
        Check(_vk.CreateCommandPool(_device, &pool, null, out _commandPool), "vkCreateCommandPool");
        var command = new CommandBufferAllocateInfo
        {
            SType = StructureType.CommandBufferAllocateInfo,
            CommandPool = _commandPool,
            Level = CommandBufferLevel.Primary,
            CommandBufferCount = 1
        };
        Check(_vk.AllocateCommandBuffers(_device, &command, out _commandBuffer), "vkAllocateCommandBuffers");
        var fence = new FenceCreateInfo { SType = StructureType.FenceCreateInfo, Flags = FenceCreateFlags.SignaledBit };
        Check(_vk.CreateFence(_device, &fence, null, out _submissionFence), "vkCreateFence");
        _imageAvailable = CreateSemaphore();
    }

    private Semaphore CreateSemaphore()
    {
        var info = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo };
        Check(_vk.CreateSemaphore(_device, &info, null, out var semaphore), "vkCreateSemaphore");
        return semaphore;
    }

    private SurfaceFormatKHR[] ReadSurfaceFormats(PhysicalDevice physical) => Enumerate<SurfaceFormatKHR>(
        (count, items) => _surfaceApi!.GetPhysicalDeviceSurfaceFormats(physical, _surface, count, items),
        "vkGetPhysicalDeviceSurfaceFormatsKHR");

    private SurfaceFormatKHR ChooseSurfaceFormat()
    {
        SurfaceFormatKHR[] formats = ReadSurfaceFormats(_physicalDevice);
        if (formats.Length == 0)
            throw new InvalidOperationException("The Vulkan surface no longer supports any formats.");
        if (formats.Length == 1 && formats[0].Format == Format.Undefined)
            return new SurfaceFormatKHR(Format.B8G8R8A8Unorm, formats[0].ColorSpace);
        foreach (var format in formats)
            if (format.ColorSpace == ColorSpaceKHR.SpaceSrgbNonlinearKhr &&
                format.Format is Format.B8G8R8A8Unorm or Format.R8G8B8A8Unorm)
                return format;
        return formats[0];
    }

    // The native window helper cannot propagate swapchain creation failures and caps its image array.
    // Keep WSI resources here; Dear ImGui still owns the graphics pipeline, textures, and draw buffers.
    private bool RebuildSwapchain(int width, int height)
    {
        _rebuild = true;
        if (width <= 0 || height <= 0)
            return false;

        Check(_surfaceApi!.GetPhysicalDeviceSurfaceCapabilities(_physicalDevice, _surface, out var caps),
            "vkGetPhysicalDeviceSurfaceCapabilitiesKHR");
        var extent = caps.CurrentExtent.Width != uint.MaxValue ? caps.CurrentExtent : new Extent2D(
            Math.Clamp((uint)width, caps.MinImageExtent.Width, caps.MaxImageExtent.Width),
            Math.Clamp((uint)height, caps.MinImageExtent.Height, caps.MaxImageExtent.Height));
        if (extent.Width == 0 || extent.Height == 0)
            return false;

        SurfaceFormatKHR format = ChooseSurfaceFormat();
        uint count = Math.Max(BackendMinImageCount, caps.MinImageCount);
        if (caps.MaxImageCount != 0)
            count = Math.Min(count, caps.MaxImageCount);
        // Composite-alpha flags are single-bit values. Select opaque when supported, otherwise any advertised mode.
        uint alpha = (uint)caps.SupportedCompositeAlpha;
        uint* families = stackalloc uint[2] { _graphicsFamily, _presentFamily };
        bool shared = _graphicsFamily != _presentFamily;

        Check(_vk.DeviceWaitIdle(_device), "vkDeviceWaitIdle (swapchain recreation)");
        DestroySwapchainImages();
        var info = new SwapchainCreateInfoKHR
        {
            SType = StructureType.SwapchainCreateInfoKhr,
            Surface = _surface,
            MinImageCount = count,
            ImageFormat = format.Format,
            ImageColorSpace = format.ColorSpace,
            ImageExtent = extent,
            ImageArrayLayers = 1,
            ImageUsage = ImageUsageFlags.ColorAttachmentBit,
            ImageSharingMode = shared ? SharingMode.Concurrent : SharingMode.Exclusive,
            QueueFamilyIndexCount = shared ? 2u : 0u,
            PQueueFamilyIndices = shared ? families : null,
            PreTransform = (caps.SupportedTransforms & SurfaceTransformFlagsKHR.IdentityBitKhr) != 0
                ? SurfaceTransformFlagsKHR.IdentityBitKhr : caps.CurrentTransform,
            CompositeAlpha = (CompositeAlphaFlagsKHR)(alpha & unchecked(0u - alpha)),
            PresentMode = PresentModeKHR.FifoKhr,
            Clipped = true,
            OldSwapchain = _swapchain
        };
        Result result = _swapchainApi!.CreateSwapchain(_device, &info, null, out var replacement);
        if (_swapchain.Handle != 0)
            _swapchainApi.DestroySwapchain(_device, _swapchain, null);
        _swapchain = default;
        if (result == Result.ErrorOutOfDateKhr)
            return false;
        Check(result, "vkCreateSwapchainKHR");
        _swapchain = replacement;
        _extent = extent;

        if (_renderPass.Handle == 0 || _renderFormat != format.Format)
        {
            DestroyRenderPasses();
            CreateRenderPasses(format.Format);
            if (_backendInitialized)
            {
                var pipeline = MainPipeline();
                _backendError = Result.Success;
                ImGui_ImplVulkan.CreateMainPipeline(&pipeline);
                Check(_backendError, "ImGui Vulkan pipeline recreation");
            }
        }

        Image[] images = Enumerate<Image>((n, items) => _swapchainApi.GetSwapchainImages(_device, _swapchain, n, items),
            "vkGetSwapchainImagesKHR");
        _images = new SwapchainImage[images.Length];
        for (int i = 0; i < images.Length; i++)
        {
            ref var image = ref _images[i];
            var viewInfo = new ImageViewCreateInfo
            {
                SType = StructureType.ImageViewCreateInfo,
                Image = images[i],
                ViewType = ImageViewType.Type2D,
                Format = format.Format,
                SubresourceRange = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, 0, 1)
            };
            Check(_vk.CreateImageView(_device, &viewInfo, null, out image.View), "vkCreateImageView");
            ImageView attachment = image.View;
            var framebuffer = new FramebufferCreateInfo
            {
                SType = StructureType.FramebufferCreateInfo,
                RenderPass = _renderPass,
                AttachmentCount = 1,
                PAttachments = &attachment,
                Width = extent.Width,
                Height = extent.Height,
                Layers = 1
            };
            Check(_vk.CreateFramebuffer(_device, &framebuffer, null, out image.Framebuffer), "vkCreateFramebuffer");
            image.RenderFinished = CreateSemaphore();
        }

        _requestedWidth = width;
        _requestedHeight = height;
        _rebuild = false;
        return true;
    }

    private void CreateRenderPasses(Format format)
    {
        // The load operation does not affect compatibility with the shared framebuffers and pipeline.
        _renderPass = CreateRenderPass(format, AttachmentLoadOp.Clear);
        _discardRenderPass = CreateRenderPass(format, AttachmentLoadOp.DontCare);
        _renderFormat = format;
    }

    private RenderPass CreateRenderPass(Format format, AttachmentLoadOp loadOp)
    {
        var attachment = new AttachmentDescription
        {
            Format = format,
            Samples = SampleCountFlags.Count1Bit,
            LoadOp = loadOp,
            StoreOp = AttachmentStoreOp.Store,
            StencilLoadOp = AttachmentLoadOp.DontCare,
            StencilStoreOp = AttachmentStoreOp.DontCare,
            InitialLayout = ImageLayout.Undefined,
            FinalLayout = ImageLayout.PresentSrcKhr
        };
        var color = new AttachmentReference(0, ImageLayout.ColorAttachmentOptimal);
        var subpass = new SubpassDescription
        {
            PipelineBindPoint = PipelineBindPoint.Graphics,
            ColorAttachmentCount = 1,
            PColorAttachments = &color
        };
        var dependency = new SubpassDependency
        {
            SrcSubpass = Vk.SubpassExternal,
            DstSubpass = 0,
            SrcStageMask = PipelineStageFlags.ColorAttachmentOutputBit,
            DstStageMask = PipelineStageFlags.ColorAttachmentOutputBit,
            DstAccessMask = AccessFlags.ColorAttachmentReadBit | AccessFlags.ColorAttachmentWriteBit
        };
        var info = new RenderPassCreateInfo
        {
            SType = StructureType.RenderPassCreateInfo,
            AttachmentCount = 1,
            PAttachments = &attachment,
            SubpassCount = 1,
            PSubpasses = &subpass,
            DependencyCount = 1,
            PDependencies = &dependency
        };
        Check(_vk.CreateRenderPass(_device, &info, null, out var renderPass), "vkCreateRenderPass");
        return renderPass;
    }

    private void DestroyRenderPasses()
    {
        if (_discardRenderPass.Handle != 0)
            _vk.DestroyRenderPass(_device, _discardRenderPass, null);
        if (_renderPass.Handle != 0)
            _vk.DestroyRenderPass(_device, _renderPass, null);
        _discardRenderPass = _renderPass = default;
    }

    private PipelineInfo MainPipeline() => new()
    {
        RenderPass = (RenderPass*)_renderPass.Handle,
        MSAASamples = SampleCountFlags.Count1Bit
    };

    private void InitializeBackend()
    {
        if (OperatingSystem.IsMacOS())
        {
            GCHandle context = GCHandle.Alloc(this);
            try
            {
                if (ImGui_ImplVulkan.LoadFunctions(Vk.Version10, &LoadBackendFunction, (void*)GCHandle.ToIntPtr(context)) == 0)
                    throw new InvalidOperationException("Could not load the native ImGui Vulkan dispatch table.");
            }
            finally
            {
                context.Free();
            }
        }

        var info = new InitInfo
        {
            ApiVersion = Vk.Version10,
            Instance = (Instance*)_instance.Handle,
            PhysicalDevice = (PhysicalDevice*)_physicalDevice.Handle,
            Device = (Device*)_device.Handle,
            QueueFamily = _graphicsFamily,
            Queue = (Queue*)_graphicsQueue.Handle,
            DescriptorPoolSize = 128,
            MinImageCount = BackendMinImageCount,
            // This is also the backend's draw-buffer ring size; with one submission in flight
            // it remains safe across swapchain image-count changes without discarding ImGui textures.
            ImageCount = Math.Max(BackendMinImageCount, (uint)_images.Length),
            PipelineInfoMain = MainPipeline(),
            CheckVkResultFn = &SaveBackendError
        };
        _backendError = Result.Success;
        _backendInitialized = ImGui_ImplVulkan.Init(&info) != 0;
        Check(_backendError, "ImGui Vulkan initialization");
        if (!_backendInitialized)
            throw new InvalidOperationException("Could not initialize the native ImGui Vulkan renderer.");
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static delegate* unmanaged[Stdcall]<void> LoadBackendFunction(sbyte* name, void* data)
    {
        try
        {
            var renderer = (VulkanRenderer)GCHandle.FromIntPtr((nint)data).Target!;
            return (delegate* unmanaged[Stdcall]<void>)(nint)renderer._vk.GetInstanceProcAddr(renderer._instance, (byte*)name);
        }
        catch
        {
            return null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void SaveBackendError(Result result)
    {
        if ((int)result < 0 && _backendError == Result.Success)
            _backendError = result;
    }

    public void NewFrame()
    {
        EnsureUsable();
        ImGui_ImplVulkan.NewFrame();
    }

    public void WaitIdle()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Check(_vk.DeviceWaitIdle(_device), "vkDeviceWaitIdle");
    }

    public void Render(ImDrawData* data, int width, int height, RenderOptions options, IApplication app)
    {
        EnsureUsable();
        if (width <= 0 || height <= 0)
        {
            _rebuild = true;
            return;
        }
        // If recording or submitting fails after acquisition, do not reuse its synchronization objects.
        _faulted = true;
        RenderFrame(data, width, height, options, app);
        _faulted = false;
    }

    private void RenderFrame(ImDrawData* data, int width, int height, RenderOptions options, IApplication app)
    {
        if ((_rebuild || width != _requestedWidth || height != _requestedHeight) && !RebuildSwapchain(width, height))
            return;

        Fence fence = _submissionFence;
        Check(_vk.WaitForFences(_device, 1, &fence, true, ulong.MaxValue), "vkWaitForFences");
        KhrSwapchain swapchainApi = _swapchainApi!;
        uint index;
        Result acquired = swapchainApi.AcquireNextImage(_device, _swapchain, AcquireTimeoutNanoseconds, _imageAvailable, default, &index);
        if (acquired is Result.Timeout or Result.NotReady)
            return;
        if (acquired == Result.ErrorOutOfDateKhr)
        {
            _rebuild = true;
            return;
        }
        if (acquired == Result.SuboptimalKhr)
            _rebuild = true; // The image was acquired and its semaphore still needs to be consumed.
        else
            Check(acquired, "vkAcquireNextImageKHR");

        Check(_vk.ResetCommandPool(_device, _commandPool, 0), "vkResetCommandPool");
        var begin = new CommandBufferBeginInfo
        {
            SType = StructureType.CommandBufferBeginInfo,
            Flags = CommandBufferUsageFlags.OneTimeSubmitBit
        };
        Check(_vk.BeginCommandBuffer(_commandBuffer, &begin), "vkBeginCommandBuffer");

        ref var image = ref _images[index];
        bool clearColor = options.ClearColor;
        RenderPass renderPass = clearColor ? _renderPass : _discardRenderPass;
        var clear = new ClearValue { Color = new ClearColorValue(0.10f, 0.12f, 0.15f, 1f) };
        var pass = new RenderPassBeginInfo
        {
            SType = StructureType.RenderPassBeginInfo,
            RenderPass = renderPass,
            Framebuffer = image.Framebuffer,
            RenderArea = new Rect2D(default, _extent),
            ClearValueCount = clearColor ? 1u : 0u,
            PClearValues = clearColor ? &clear : null
        };
        var frame = new RenderFrameContext(Graphics, (int)_extent.Width, (int)_extent.Height,
            new VulkanFrameContext(_commandBuffer, renderPass, image.Framebuffer, _renderFormat, index));
        _vk.CmdBeginRenderPass(_commandBuffer, &pass, SubpassContents.Inline);
        app.DrawBeforeImGui(frame);
        if (data != null)
            DrawImGui(data, width, height);
        app.DrawAfterImGui(frame);
        _vk.CmdEndRenderPass(_commandBuffer);
        Check(_vk.EndCommandBuffer(_commandBuffer), "vkEndCommandBuffer");

        Semaphore acquiredSemaphore = _imageAvailable;
        // A graphics fence only covers the submit, not a present wait. Reacquiring the same image
        // proves its previous presentation consumed this image's render-finished semaphore.
        Semaphore renderedSemaphore = image.RenderFinished;
        CommandBuffer command = _commandBuffer;
        var stage = PipelineStageFlags.ColorAttachmentOutputBit;
        var submit = new SubmitInfo
        {
            SType = StructureType.SubmitInfo,
            WaitSemaphoreCount = 1,
            PWaitSemaphores = &acquiredSemaphore,
            PWaitDstStageMask = &stage,
            CommandBufferCount = 1,
            PCommandBuffers = &command,
            SignalSemaphoreCount = 1,
            PSignalSemaphores = &renderedSemaphore
        };
        Check(_vk.ResetFences(_device, 1, &fence), "vkResetFences");
        Check(_vk.QueueSubmit(_graphicsQueue, 1, &submit, fence), "vkQueueSubmit");

        SwapchainKHR swapchain = _swapchain;
        var present = new PresentInfoKHR
        {
            SType = StructureType.PresentInfoKhr,
            WaitSemaphoreCount = 1,
            PWaitSemaphores = &renderedSemaphore,
            SwapchainCount = 1,
            PSwapchains = &swapchain,
            PImageIndices = &index
        };
        Result presented = swapchainApi.QueuePresent(_presentQueue, &present);
        if (presented is Result.ErrorOutOfDateKhr or Result.SuboptimalKhr)
            _rebuild = true;
        else
            Check(presented, "vkQueuePresentKHR");
    }

    private void DrawImGui(ImDrawData* data, int width, int height)
    {
        _backendError = Result.Success;
        ImVec2 scale = data->FramebufferScale;
        try
        {
            // Surface capabilities can clamp the swapchain extent independently of the window size.
            if (data->DisplaySize.x > 0 && data->DisplaySize.y > 0 &&
                (_extent.Width != (uint)width || _extent.Height != (uint)height))
                data->FramebufferScale = new ImVec2 { x = _extent.Width / data->DisplaySize.x, y = _extent.Height / data->DisplaySize.y };
            ImGui_ImplVulkan.RenderDrawData(data, (CommandBuffer*)_commandBuffer.Handle);
        }
        finally
        {
            data->FramebufferScale = scale;
        }
        Check(_backendError, "ImGui Vulkan drawing");
    }

    private void EnsureUsable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_faulted)
            throw new InvalidOperationException("The Vulkan renderer cannot continue after a frame failed.");
    }

    private void DestroySwapchainImages()
    {
        foreach (var image in _images)
        {
            if (image.Framebuffer.Handle != 0)
                _vk.DestroyFramebuffer(_device, image.Framebuffer, null);
            if (image.View.Handle != 0)
                _vk.DestroyImageView(_device, image.View, null);
            if (image.RenderFinished.Handle != 0)
                _vk.DestroySemaphore(_device, image.RenderFinished, null);
        }
        _images = [];
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        try
        {
            if (_device.Handle != 0)
                DestroyDevice();
        }
        finally
        {
            if (_surface.Handle != 0)
                _surfaceApi!.DestroySurface(_instance, _surface, null);
            _surfaceApi?.Dispose();
            if (_instance.Handle != 0)
                _vk.DestroyInstance(_instance, null);
            _vk.Dispose();
        }
    }

    private void DestroyDevice()
    {
        try
        {
            _vk.DeviceWaitIdle(_device);
            if (_backendInitialized)
                ImGui_ImplVulkan.Shutdown();
        }
        finally
        {
            DestroySwapchainImages();
            if (_swapchain.Handle != 0)
                _swapchainApi!.DestroySwapchain(_device, _swapchain, null);
            DestroyRenderPasses();
            if (_imageAvailable.Handle != 0)
                _vk.DestroySemaphore(_device, _imageAvailable, null);
            if (_submissionFence.Handle != 0)
                _vk.DestroyFence(_device, _submissionFence, null);
            if (_commandPool.Handle != 0)
                _vk.DestroyCommandPool(_device, _commandPool, null);
            _swapchainApi?.Dispose();
            _vk.DestroyDevice(_device, null);
        }
    }

    private unsafe delegate Result Enumeration<T>(uint* count, T* items) where T : unmanaged;

    private static T[] Enumerate<T>(Enumeration<T> query, string operation) where T : unmanaged
    {
        while (true)
        {
            uint count = 0;
            Check(query(&count, null), operation);
            if (count == 0)
                return [];
            T[] items = new T[count];
            Result result;
            fixed (T* ptr = items)
                result = query(&count, ptr);
            if (result == Result.Incomplete)
                continue;
            Check(result, operation);
            return count == items.Length ? items : items[..(int)count];
        }
    }

    private static void Check(Result result, string operation)
    {
        if (result != Result.Success)
            throw new InvalidOperationException($"{operation} failed: {result} ({(int)result}).");
    }
}
