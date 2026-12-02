using System.Windows;
using System.Windows.Input;
using Islet.Core.Taskbar;

namespace Islet.App.Taskbar;

// Drag an icon sideways to move it. The list capture takes the mouse from the button, so the drop does not
// also count as a click.
internal sealed partial class TaskbarWindow
{
    private TaskButton? _dragCandidate;
    private Point _dragStart;
    private bool _dragging;

    private void InitReorder()
    {
        Tasks.PreviewMouseMove += OnTasksMouseMove;
        Tasks.PreviewMouseLeftButtonUp += (_, e) =>
        {
            _dragCandidate = null;
            if (_dragging)
            {
                e.Handled = true;
                Tasks.ReleaseMouseCapture();
            }
        };
        Tasks.LostMouseCapture += (_, _) => EndDrag();
    }

    private void OnTasksMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _dragCandidate = null;
            return;
        }
        var position = e.GetPosition(Tasks);
        if (!_dragging)
        {
            if (_dragCandidate is null || Math.Abs(position.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance * 2)
                return;
            _dragging = true;
            _pressed = null;
            ClosePreview();
            _dragCandidate.Dragging = true;
            Tasks.CaptureMouse();
        }
        if (_dragCandidate is not { } dragged || _buttons.Count == 0)
            return;
        var slot = Tasks.ActualWidth / _buttons.Count;
        var target = Math.Clamp((int)(position.X / slot), 0, _buttons.Count - 1);
        var from = _buttons.IndexOf(dragged);
        if (from >= 0 && from != target)
            _buttons.Move(from, target);
    }

    private void BeginDragCandidate(TaskButton button, MouseButtonEventArgs e)
    {
        _dragCandidate = button;
        _dragStart = e.GetPosition(Tasks);
    }

    private void EndDrag()
    {
        if (!_dragging)
            return;
        _dragging = false;
        if (_dragCandidate is { } dragged)
            dragged.Dragging = false;
        _dragCandidate = null;
        var layout = TaskbarLayoutStore.Current;
        TaskbarLayoutStore.Save(layout with { Order = TaskbarModel.MergeOrder(layout.Order, [.. _buttons.Select(b => b.Entry.Key)]) });
    }
}
