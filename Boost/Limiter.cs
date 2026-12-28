namespace AgyPet.Boost;

// Holds peaks under the ceiling. It looks 2 ms ahead, so it can turn down before a peak instead of cutting it off.
internal sealed class Limiter(uint rate, float ceiling)
{
    private readonly int _ahead = (int)(rate / 500);
    private readonly float[] _left = new float[rate / 500], _right = new float[rate / 500];
    private readonly float _release = 1f - MathF.Exp(-1f / (0.1f * rate));
    private float _gain = 1, _target = 1, _step;
    private int _at, _hold;
    private long _frames, _limited;

    public double LimitedShare => _frames == 0 ? 0 : (double)_limited / _frames;

    public void Next(float left, float right, out float outLeft, out float outRight)
    {
        float peak = Math.Max(Math.Abs(left), Math.Abs(right));
        float needed = peak > ceiling ? ceiling / peak : 1;
        if (needed < _target) { _target = needed; _step = Math.Max(_step, (_gain - _target) / _ahead); _hold = _ahead * 2; }
        else if (needed < 1 && needed <= _target * 1.05f) _hold = _ahead * 2;
        if (_gain > _target) _gain = Math.Max(_gain - _step, _target);
        else if (_hold > 0) _hold--;
        else { _target = 1; _step = 0; _gain += (1 - _gain) * _release; }
        (outLeft, outRight) = (_left[_at] * _gain, _right[_at] * _gain);
        (_left[_at], _right[_at]) = (left, right);
        _at = (_at + 1) % _ahead;
        _frames++;
        if (_gain < 0.99f) _limited++;
        outLeft = Math.Clamp(outLeft, -ceiling, ceiling);
        outRight = Math.Clamp(outRight, -ceiling, ceiling);
    }
}
