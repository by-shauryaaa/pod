namespace AgyPet.Boost;

// Plays very slightly faster or slower by working out the sound between two samples (32 neighbours, windowed sinc). The speed can change
// at any moment without a jump, because the position in the sound carries on.
internal sealed class Stretcher
{
    private const int Taps = 32, Steps = 512;
    private static readonly float[] Table = Build();
    private readonly float[] _left = new float[Taps * 2], _right = new float[Taps * 2]; // Kept twice, so the last 32 are always in one piece.
    private int _at;
    private double _position;

    public double Speed { get; set; } = 1;

    private static float[] Build()
    {
        var table = new float[(Steps + 1) * Taps];
        for (int step = 0; step <= Steps; step++)
        {
            double sum = 0;
            for (int k = 0; k < Taps; k++)
            {
                double x = k - (Taps / 2 - 1) - (double)step / Steps, w = x / (Taps / 2);
                double window = Math.Abs(w) >= 1 ? 0 : 0.42 + 0.5 * Math.Cos(Math.PI * w) + 0.08 * Math.Cos(2 * Math.PI * w);
                double value = (Math.Abs(x) < 1e-9 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x)) * window;
                table[step * Taps + k] = (float)value; sum += value;
            }
            for (int k = 0; k < Taps; k++) table[step * Taps + k] /= (float)sum;
        }
        return table;
    }

    // Takes one stereo sample and writes none, one or two. Returns how many.
    public int Next(float left, float right, Span<float> output)
    {
        _left[_at] = _left[_at + Taps] = left; _right[_at] = _right[_at + Taps] = right;
        _at = (_at + 1) % Taps;
        int count = 0;
        for (; _position < 1; _position += Speed, count++)
        {
            double place = _position * Steps; int step = (int)place; float part = (float)(place - step);
            var a = Table.AsSpan(step * Taps, Taps); var b = Table.AsSpan(Math.Min(step + 1, Steps) * Taps, Taps);
            var l = _left.AsSpan(_at, Taps); var r = _right.AsSpan(_at, Taps);
            float sumLeft = 0, sumRight = 0;
            for (int k = 0; k < Taps; k++) { float weight = a[k] + (b[k] - a[k]) * part; sumLeft += l[k] * weight; sumRight += r[k] * weight; }
            output[count * 2] = sumLeft; output[count * 2 + 1] = sumRight;
        }
        _position -= 1;
        return count;
    }
}
