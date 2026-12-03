using System.Text;
using Android.App;
using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using ImGui4NET;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace ImGui4NET.Template.MultiPlatforms.AndroidHost;

[Activity(Name = "com.imgui4net.sample.MainActivity", MainLauncher = true, Exported = true)]
public sealed class MainActivity : Activity, ISurfaceHolderCallback, Choreographer.IFrameCallback,
    View.IOnTouchListener, View.IOnGenericMotionListener, View.IOnFocusChangeListener, View.IOnApplyWindowInsetsListener
{
    private const string LogTag = "ImGui4NET";
    private const string RendererKey = "renderer";
    private readonly IApplication _app = new SimpleApplication();
    private ImGuiSurfaceView? _view;
    private TextSelectionMenu? _textMenu;
    private long _longPressStart;
    private float _touchX, _touchY;
    private int _touchSlop;
    private Surface? _surface;
    private RenderSession? _session;
    private string? _backend;
    private bool _resumed, _framePosted;
    private int _width, _height, _notifiedWidth, _notifiedHeight;
    private int _pointer = -1;
    private readonly HashSet<ImGuiKey> _pressedKeys = new();

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _app.Create();
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
            Window?.SetDecorFitsSystemWindows(false);
        string? requested = savedInstanceState is null
            ? Intent?.GetStringExtra(RendererKey)
            : savedInstanceState.GetString(RendererKey);
        switch (requested?.Trim().ToLowerInvariant())
        {
            case null when savedInstanceState is not null: ShowSelector(); break;
            case null:
            case "gles": StartRenderer("gles"); break;
            case "vulkan": StartRenderer("vulkan"); break;
            default: ShowSelector("Unknown renderer. Choose gles or vulkan."); break;
        }
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        outState.PutString(RendererKey, _backend);
        base.OnSaveInstanceState(outState);
    }

    protected override void OnResume()
    {
        base.OnResume();
        _resumed = true;
        ScheduleFrame();
    }

    protected override void OnPause()
    {
        _resumed = false;
        StopRendering();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        try
        {
            try { DetachSurface(); }
            finally { _app.Dispose(); }
        }
        finally
        {
            base.OnDestroy();
        }
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (!hasFocus)
            CancelInput();
    }

    public void OnFocusChange(View? view, bool hasFocus)
    {
        if (!hasFocus && view == _view)
            CancelInput();
    }

    private void ShowSelector(string? message = null)
    {
        DetachSurface();
        _backend = null;
        var layout = new LinearLayout(this) { Orientation = Orientation.Vertical };
        int padding = (int)(16 * (Resources?.DisplayMetrics?.Density ?? 1f));
        layout.SetPadding(padding, padding, padding, padding);
        layout.AddView(new TextView(this) { Text = message ?? "Choose a renderer", TextSize = 20 });
        var gles = new Button(this) { Text = "OpenGL ES 3.0" };
        gles.Click += (_, _) => StartRenderer("gles");
        layout.AddView(gles);
        var vulkan = new Button(this) { Text = "Vulkan" };
        vulkan.Click += (_, _) => StartRenderer("vulkan");
        layout.AddView(vulkan);
        SetSafeContent(layout);
    }

    private void StartRenderer(string backend)
    {
        DetachSurface();
        _backend = backend;
        var view = new ImGuiSurfaceView(this, CommitText, PressImeKey);
        _view = view;
        _touchSlop = ViewConfiguration.Get(this)!.ScaledTouchSlop;
        _textMenu = new TextSelectionMenu(view, (id, key) => _session?.TextShortcut(id, key));
        view.Holder!.SetFormat(Format.Rgba8888);
        view.Holder.AddCallback(this);
        view.SetOnTouchListener(this);
        view.SetOnGenericMotionListener(this);
        view.OnFocusChangeListener = this;

        var layout = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var choose = new Button(this) { Text = "Choose renderer" };
        choose.Click += (_, _) => ShowSelector();
        layout.AddView(choose);
        layout.AddView(view, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
        SetSafeContent(layout);
        view.RequestFocus();
    }

    private void SetSafeContent(View content)
    {
        var container = new FrameLayout(this);
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
            container.SetOnApplyWindowInsetsListener(this);
        container.AddView(content, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        SetContentView(container);
        container.RequestApplyInsets();
    }

    public WindowInsets OnApplyWindowInsets(View view, WindowInsets insets)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var safe = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() |
                WindowInsets.Type.Ime())!;
            view.SetPadding(safe.Left, safe.Top, safe.Right, safe.Bottom);
        }
        return insets;
    }

    private void DetachSurface()
    {
        StopRendering();
        _textMenu?.Dispose();
        _textMenu = null;
        if (_view is { } view)
        {
            view.Holder?.RemoveCallback(this);
            view.SetOnTouchListener(null);
            view.SetOnGenericMotionListener(null);
            view.OnFocusChangeListener = null;
            _view = null;
        }
        _surface = null;
        _width = _height = 0;
    }

    public void SurfaceCreated(ISurfaceHolder holder)
    {
        _surface = holder.Surface;
        ScheduleFrame();
    }

    public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height)
    {
        _surface = holder.Surface;
        _width = width;
        _height = height;
        ScheduleFrame();
    }

    public void SurfaceDestroyed(ISurfaceHolder holder)
    {
        _surface = null;
        _width = _height = 0;
        StopRendering();
    }

    private bool CanRender => _resumed && _surface is { IsValid: true } && _width > 0 && _height > 0;

    private void ScheduleFrame()
    {
        if (!_framePosted && CanRender)
        {
            Choreographer.Instance!.PostFrameCallback(this);
            _framePosted = true;
        }
    }

    public void DoFrame(long frameTimeNanos)
    {
        _framePosted = false;
        if (!CanRender || _backend is not { } backend)
            return;
        try
        {
            if (_width != _notifiedWidth || _height != _notifiedHeight)
            {
                _app.Resize(_width, _height);
                (_notifiedWidth, _notifiedHeight) = (_width, _height);
            }
            _session ??= new RenderSession(this, _surface!, backend, _width, _height, Resources?.DisplayMetrics?.Density ?? 1f, _app);
            _session.Render(_width, _height);
            bool longPressed = _longPressStart != 0 &&
                Stopwatch.GetElapsedTime(_longPressStart).TotalMilliseconds >= ViewConfiguration.LongPressTimeout;
            if (longPressed)
            {
                _longPressStart = 0;
                _session.SelectWord();
            }
            TextEditorState editor = _session.GetTextEditor();
            bool editing = _view is { HasFocus: true } && HasWindowFocus;
            _view?.SetImeWanted(editing && editor.Id != 0 && !editor.ReadOnly, editor.Multiline, editor.Password, editor.Id);
            _textMenu?.Update(editing ? editor : default, _pointer != -1 && !longPressed);
            ScheduleFrame();
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, ex.ToString());
            ShowSelector($"{backend}: {ex.Message}");
        }
    }

    private void StopRendering()
    {
        if (_framePosted)
        {
            Choreographer.Instance!.RemoveFrameCallback(this);
            _framePosted = false;
        }
        _view?.SetImeWanted(false, false);
        _textMenu?.Update(default, false);
        RenderSession? session = _session;
        try
        {
            try { CancelInput(); }
            finally
            {
                _session = null;
                session?.Dispose();
            }
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, ex.ToString());
        }
    }

    private void CancelInput()
    {
        CancelTouch();
        _session?.KeyModifiers(false, false, false, false);
        foreach (ImGuiKey key in _pressedKeys)
        {
            _session?.Key(key, false);
            _app.KeyUp(key);
        }
        _pressedKeys.Clear();
    }

    private void CancelTouch()
    {
        _longPressStart = 0;
        if (_pointer == -1)
            return;
        _pointer = -1;
        _session?.CancelTouch();
        _app.PointerCancel();
    }

    public bool OnTouch(View? view, MotionEvent? e)
    {
        if (e is null)
            return true;
        if (e.ActionMasked == MotionEventActions.Down)
            view?.RequestFocus();
        if (_session is not { } session)
            return true;

        int actionIndex = e.ActionIndex;
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                CancelTouch();
                _pointer = e.GetPointerId(actionIndex);
                _touchX = e.GetX(actionIndex);
                _touchY = e.GetY(actionIndex);
                _longPressStart = Stopwatch.GetTimestamp();
                Touch(actionIndex, true);
                break;
            case MotionEventActions.Move:
                int index = _pointer == -1 ? -1 : e.FindPointerIndex(_pointer);
                if (index >= 0)
                {
                    if (Math.Abs(e.GetX(index) - _touchX) > _touchSlop || Math.Abs(e.GetY(index) - _touchY) > _touchSlop)
                        _longPressStart = 0;
                    Touch(index, null);
                }
                break;
            case MotionEventActions.Up:
            case MotionEventActions.PointerUp:
                if (e.GetPointerId(actionIndex) == _pointer)
                {
                    _pointer = -1;
                    _longPressStart = 0;
                    Touch(actionIndex, false);
                }
                break;
            case MotionEventActions.Cancel:
                CancelTouch();
                break;
        }
        return true;

        void Touch(int index, bool? down)
        {
            float x = e.GetX(index), y = e.GetY(index);
            session.Touch(x, y, down);
            switch (down)
            {
                case true: _app.PointerDown(0, x, y); break;
                case false: _app.PointerUp(0, x, y); break;
                case null: _app.PointerMove(x, y); break;
            }
        }
    }

    private void CommitText(string text)
    {
        if (_session is not { } session)
            return;
        foreach (Rune rune in text.EnumerateRunes())
        {
            uint codepoint = (uint)rune.Value;
            session.TextInput(codepoint);
            _app.TextInput(codepoint);
        }
    }

    private void PressImeKey(Keycode code, int count)
    {
        ImGuiKey key = AndroidKeyboard.Map(code);
        if (_session is not { } session || key == ImGuiKey.ImGuiKey_None)
            return;
        for (int i = 0; i < count; i++)
        {
            session.Key(key, true);
            _app.KeyDown(key);
            session.Key(key, false);
            _app.KeyUp(key);
        }
    }

    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e is null || _view is not { HasFocus: true } || _session is not { } session ||
            e.IsSystem || e.KeyCode == Keycode.Back ||
            (e.Flags & (KeyEventFlags.SoftKeyboard | KeyEventFlags.VirtualHardKey)) != 0 ||
            e.Action is not (KeyEventActions.Down or KeyEventActions.Up))
            return base.DispatchKeyEvent(e);

        bool down = e.Action == KeyEventActions.Down;
        ImGuiKey key = AndroidKeyboard.Map(e.KeyCode);
        uint codepoint = down ? AndroidKeyboard.TextCodepoint(e) : 0;
        if (key == ImGuiKey.ImGuiKey_None && codepoint == 0)
            return base.DispatchKeyEvent(e);

        session.KeyModifiers(e.IsCtrlPressed, e.IsShiftPressed, e.IsAltPressed, e.IsMetaPressed);
        if (key != ImGuiKey.ImGuiKey_None &&
            (down ? e.RepeatCount == 0 && _pressedKeys.Add(key) : _pressedKeys.Remove(key)))
        {
            session.Key(key, down);
            if (down)
                _app.KeyDown(key);
            else
                _app.KeyUp(key);
        }
        if (codepoint != 0)
        {
            session.TextInput(codepoint);
            _app.TextInput(codepoint);
        }
        return true;
    }

    public bool OnGenericMotion(View? view, MotionEvent? e)
    {
        if (view != _view || _session is not { } session || e is null ||
            e.ActionMasked != MotionEventActions.Scroll || (e.Source & InputSourceType.ClassPointer) == 0)
            return false;

        float x = e.GetAxisValue(Axis.Hscroll), y = e.GetAxisValue(Axis.Vscroll);
        if (x == 0 && y == 0)
            return false;
        session.Scroll(e.GetX(), e.GetY(), x, y);
        _app.Scroll(x, y);
        return true;
    }
}
