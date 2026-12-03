using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Android.Content;
using Android.Util;
using ImGui4NET;

namespace ImGui4NET.Template.MultiPlatforms.AndroidHost;

internal sealed unsafe class AndroidClipboard : IDisposable
{
    private readonly Context _context;
    private readonly ClipboardManager _manager;
    private GCHandle _handle;
    private nint _text;

    public AndroidClipboard(Context context)
    {
        _context = context;
        _manager = (ClipboardManager)context.GetSystemService(Context.ClipboardService)!;
        _handle = GCHandle.Alloc(this);
        ImGuiPlatformIO* platform = ImGui.GetPlatformIO();
        platform->Platform_ClipboardUserData = (void*)GCHandle.ToIntPtr(_handle);
        platform->Platform_GetClipboardTextFn = &GetText;
        platform->Platform_SetClipboardTextFn = &SetText;
    }

    private static AndroidClipboard FromContext(ImGuiContext* context) => (AndroidClipboard)GCHandle.FromIntPtr(
        (nint)ImGui.GetPlatformIO(context)->Platform_ClipboardUserData).Target!;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static sbyte* GetText(ImGuiContext* context)
    {
        try
        {
            AndroidClipboard clipboard = FromContext(context);
            string? text = clipboard._manager.PrimaryClip is { ItemCount: > 0 } clip
                ? clip.GetItemAt(0)?.CoerceToText(clipboard._context) : null;
            Marshal.FreeCoTaskMem(clipboard._text);
            clipboard._text = 0;
            if (text is not null)
                clipboard._text = Marshal.StringToCoTaskMemUTF8(text);
            return (sbyte*)clipboard._text;
        }
        catch (Exception ex)
        {
            Log.Warn("ImGui4NET", $"Clipboard read failed: {ex.GetType().Name}");
            return null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void SetText(ImGuiContext* context, sbyte* text)
    {
        try
        {
            FromContext(context)._manager.PrimaryClip = ClipData.NewPlainText("ImGui", Marshal.PtrToStringUTF8((nint)text));
        }
        catch (Exception ex)
        {
            Log.Warn("ImGui4NET", $"Clipboard write failed: {ex.GetType().Name}");
        }
    }

    public void Dispose()
    {
        Marshal.FreeCoTaskMem(_text);
        _text = 0;
        if (_handle.IsAllocated)
            _handle.Free();
    }
}
