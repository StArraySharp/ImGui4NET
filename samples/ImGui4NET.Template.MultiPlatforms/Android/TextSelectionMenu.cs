using Android.Graphics;
using Android.Views;
using ImGui4NET;
using static ImGui4NET.ImGuiKey;

namespace ImGui4NET.Template.MultiPlatforms.AndroidHost;

internal sealed class TextSelectionMenu(View view, Action<uint, ImGuiKey> shortcut) : ActionMode.Callback2
{
    private ActionMode? _mode;
    private TextEditorState _state;
    private (uint Id, int Start, int End) _dismissed;

    public void Update(TextEditorState state, bool touching)
    {
        var selection = (state.Id, state.Start, state.End);
        if (!state.HasSelection || state.Password)
        {
            Hide();
            _dismissed = default;
            return;
        }
        if (touching || selection == _dismissed)
            return;

        bool writableChanged = _state.ReadOnly != state.ReadOnly;
        bool anchorChanged = _state.X != state.X || _state.Y != state.Y || _state.LineHeight != state.LineHeight;
        _state = state;
        if (_mode is null)
            _mode = view.StartActionMode(this, ActionModeType.Floating);
        else
        {
            if (writableChanged)
                _mode.Invalidate();
            if (anchorChanged)
                _mode.InvalidateContentRect();
        }
    }

    public void Hide()
    {
        _mode?.Finish();
        _mode = null;
    }

    public override bool OnCreateActionMode(ActionMode? mode, IMenu? menu)
    {
        if (menu is null)
            return false;
        menu.Add(0, global::Android.Resource.Id.Cut, 0, global::Android.Resource.String.Cut);
        menu.Add(0, global::Android.Resource.Id.Copy, 1, global::Android.Resource.String.Copy);
        menu.Add(0, global::Android.Resource.Id.Paste, 2, global::Android.Resource.String.Paste);
        menu.Add(0, global::Android.Resource.Id.SelectAll, 3, global::Android.Resource.String.SelectAll);
        return true;
    }

    public override bool OnPrepareActionMode(ActionMode? mode, IMenu? menu)
    {
        menu?.FindItem(global::Android.Resource.Id.Cut)?.SetVisible(!_state.ReadOnly);
        menu?.FindItem(global::Android.Resource.Id.Paste)?.SetVisible(!_state.ReadOnly);
        return true;
    }

    public override bool OnActionItemClicked(ActionMode? mode, IMenuItem? item)
    {
        var key = item?.ItemId switch
        {
            global::Android.Resource.Id.Cut => ImGuiKey_X,
            global::Android.Resource.Id.Copy => ImGuiKey_C,
            global::Android.Resource.Id.Paste => ImGuiKey_V,
            global::Android.Resource.Id.SelectAll => ImGuiKey_A,
            _ => ImGuiKey_None
        };
        if (key == ImGuiKey_None)
            return false;
        shortcut(_state.Id, key);
        if (key != ImGuiKey_A)
            mode?.Finish();
        return true;
    }

    public override void OnGetContentRect(ActionMode? mode, View? origin, Rect? rect)
    {
        int x = Math.Clamp(_state.X, 0, Math.Max(0, view.Width - 1));
        int y = Math.Clamp(_state.Y, 0, Math.Max(0, view.Height - 1));
        rect?.Set(x, y, x + 1, Math.Min(view.Height, y + _state.LineHeight));
    }

    public override void OnDestroyActionMode(ActionMode? mode)
    {
        _dismissed = (_state.Id, _state.Start, _state.End);
        _mode = null;
    }
}

internal readonly record struct TextEditorState(uint Id, int Start, int End, bool ReadOnly, bool Password,
    bool Multiline, int X, int Y, int LineHeight)
{
    public bool HasSelection => Id != 0 && Start != End;
}
