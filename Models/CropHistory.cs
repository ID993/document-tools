using System.Drawing;

namespace WatermarkApp.Models;

public sealed class CropHistory
{
    private readonly List<Rectangle> _states = new();
    private int _index = -1;

    public bool CanUndo => _index > 0;
    public bool CanRedo => _index >= 0 && _index < _states.Count - 1;

    public void Reset(Rectangle state)
    {
        _states.Clear();
        _states.Add(state);
        _index = 0;
    }

    public void Push(Rectangle state)
    {
        if (_index >= 0 && _states[_index] == state)
            return;

        if (_index < _states.Count - 1)
        {
            _states.RemoveRange(
                _index + 1,
                _states.Count - (_index + 1));
        }

        _states.Add(state);
        _index = _states.Count - 1;
    }

    public bool TryUndo(out Rectangle state)
    {
        state = default;

        if (!CanUndo)
            return false;

        _index--;
        state = _states[_index];
        return true;
    }

    public bool TryRedo(out Rectangle state)
    {
        state = default;

        if (!CanRedo)
            return false;

        _index++;
        state = _states[_index];
        return true;
    }
}
