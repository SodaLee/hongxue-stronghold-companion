namespace HongxueCompanion.Core.Services;

/// <summary>One attempt per opening; confirmed gameplay or the run lobby rearms it, missing OCR does not.</summary>
public sealed class InformationScreenState
{
    private readonly object _sync = new();
    private int _openingFrames;
    private int _outsideOpeningFrames;
    private bool _consumed;
    private bool _runStarted;
    private SoloSide _selected;
    private int _oppositeFrames;

    public bool WatchingGroup { get { lock (_sync) return _selected != SoloSide.None; } }

    public bool ObserveGroup(SoloSide side)
    {
        lock (_sync)
        {
            if (_selected == SoloSide.None || side == SoloSide.None || side == _selected)
            {
                _oppositeFrames = 0;
                return false;
            }
            if (++_oppositeFrames < 2) return false;
            _oppositeFrames = 0;
            return true; // MarkRecorded commits the change only after successful publication.
        }
    }

    public bool IsConsumed { get { lock (_sync) return _consumed; } }

    public bool Observe(bool opening, bool canRearm)
    {
        lock (_sync)
        {
            if (!opening) _oppositeFrames = 0;
            if (canRearm)
            {
                _openingFrames = 0;
                if (++_outsideOpeningFrames >= 2)
                {
                    _consumed = _runStarted = false;
                    _selected = SoloSide.None;
                }
                return false;
            }
            _outsideOpeningFrames = 0;
            if (!opening)
            {
                _openingFrames = 0;
                return false;
            }
            if (_consumed || ++_openingFrames < 2) return false;
            _consumed = true;
            return true;
        }
    }

    public void MarkRecorded(SoloSide side = SoloSide.None)
    {
        lock (_sync)
        {
            _consumed = true;
            _selected = side;
            _oppositeFrames = 0;
            _openingFrames = _outsideOpeningFrames = 0;
        }
    }

    public bool TryStartNewRun(bool bansChanged)
    {
        lock (_sync)
        {
            if (_runStarted && !bansChanged) return false;
            _runStarted = _consumed = true;
            _selected = SoloSide.None;
            _oppositeFrames = 0;
            _openingFrames = _outsideOpeningFrames = 0;
            return true;
        }
    }

    public void Suspend()
    {
        lock (_sync) _oppositeFrames = _openingFrames = _outsideOpeningFrames = 0;
    }
}
