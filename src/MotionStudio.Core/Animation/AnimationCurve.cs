namespace MotionStudio.Core.Animation;

/// <summary>補間方式。将来の Graph Editor 接続編集を見据えたデータ構造。</summary>
public enum Interpolation
{
    Hold,       // 前のキーフレーム値を保持
    Linear,     // 線形補間
    Bezier,     // ベジェ補間 (コントロールポイント使用)
    EaseIn,     // 緩やかに加速
    EaseOut,    // 緩やかに減速
    EaseInOut,  // 緩やかに加速・減速
}

/// <summary>単一キーフレーム。</summary>
public readonly record struct Keyframe(Time Time, float Value, Interpolation Interpolation = Interpolation.Linear)
{
    /// <summary>ベジェ補間用の出側接点 (時間方向は正規化 0..1)。</summary>
    public float OutTangentX { get; init; } = 1f / 3f;
    public float OutTangentY { get; init; } = 0f;
    /// <summary>ベジェ補間用の入側接点。</summary>
    public float InTangentX { get; init; } = 2f / 3f;
    public float InTangentY { get; init; } = 0f;
}

/// <summary>アニメーション曲線。1 つのプロパティに対する時系列値。</summary>
public sealed class AnimationCurve
{
    private readonly List<Keyframe> _keys = new();

    public IReadOnlyList<Keyframe> Keys => _keys;

    public void Add(Keyframe key)
    {
        var dummy = new Keyframe(key.Time, key.Value);
        var idx = _keys.BinarySearch(dummy, KeyframeTimeComparer.Instance);
        if (idx < 0) idx = ~idx;
        _keys.Insert(idx, key);
    }

    public bool RemoveAt(Time time)
    {
        var dummy = new Keyframe(time, 0);
        var idx = _keys.BinarySearch(dummy, KeyframeTimeComparer.Instance);
        if (idx < 0) return false;
        _keys.RemoveAt(idx);
        return true;
    }

    /// <summary>指定時刻での値を補間取得。</summary>
    public float Evaluate(Time time)
    {
        if (_keys.Count == 0) return 0f;
        if (_keys.Count == 1) return _keys[0].Value;
        if (time <= _keys[0].Time) return _keys[0].Value;
        if (time >= _keys[^1].Time) return _keys[^1].Value;

        // 区間を探す
        var dummy = new Keyframe(time, 0);
        var idx = _keys.BinarySearch(dummy, KeyframeTimeComparer.Instance);
        if (idx >= 0) return _keys[idx].Value; // ちょうどキーフレーム上

        var insertIdx = ~idx;
        var left = _keys[insertIdx - 1];
        var right = _keys[insertIdx];

        return Interpolate(left, right, time);
    }

    private static float Interpolate(Keyframe left, Keyframe right, Time time)
    {
        var leftT = (double)left.Time.Ticks;
        var rightT = (double)right.Time.Ticks;
        var t = (double)time.Ticks;
        if (rightT <= leftT) return right.Value;
        var normalizedT = (float)((t - leftT) / (rightT - leftT));

        return left.Interpolation switch
        {
            Interpolation.Hold => left.Value,
            Interpolation.Linear => MathHelper.Lerp(left.Value, right.Value, normalizedT),
            Interpolation.EaseIn => MathHelper.Lerp(left.Value, right.Value, EaseIn(normalizedT)),
            Interpolation.EaseOut => MathHelper.Lerp(left.Value, right.Value, EaseOut(normalizedT)),
            Interpolation.EaseInOut => MathHelper.Lerp(left.Value, right.Value, EaseInOut(normalizedT)),
            Interpolation.Bezier => MathHelper.Lerp(left.Value, right.Value, EvaluateBezier(normalizedT, left.OutTangentX, left.OutTangentY, right.InTangentX, right.InTangentY)),
            _ => left.Value
        };
    }

    private static float EaseIn(float t) => t * t;
    private static float EaseOut(float t) => 1f - (1f - t) * (1f - t);
    private static float EaseInOut(float t) => t < 0.5f ? 2f * t * t : 1f - System.MathF.Pow(-2f * t + 2f, 2) / 2f;

    /// <summary>4 点ベジェ曲線の y 値を x=normalizedT における近似で取得。</summary>
    private static float EvaluateBezier(float t, float p1x, float p1y, float p2x, float p2y)
    {
        // x(t) を反転して t を求める (ニュートン法の簡易版)
        float x = t;
        for (int i = 0; i < 8; i++)
        {
            var cx = 3f * p1x;
            var bx = 3f * (p2x - p1x) - cx;
            var ax = 1f - cx - bx;
            var curX = ((ax * x + bx) * x + cx) * x;
            var slope = (3f * ax * x + 2f * bx) * x + cx;
            if (System.MathF.Abs(slope) < 1e-6f) break;
            x -= (curX - t) / slope;
            x = System.Math.Clamp(x, 0f, 1f);
        }
        var cy = 3f * p1y;
        var by = 3f * (p2y - p1y) - cy;
        var ay = 1f - cy - by;
        return ((ay * x + by) * x + cy) * x;
    }

    private sealed class KeyframeTimeComparer : IComparer<Keyframe>
    {
        public static readonly KeyframeTimeComparer Instance = new();
        public int Compare(Keyframe x, Keyframe y)
        {
            return x.Time.Ticks.CompareTo(y.Time.Ticks);
        }
    }
}

internal static class MathHelper
{
    public static float Lerp(float a, float b, float t) => a + (b - a) * System.Math.Clamp(t, 0f, 1f);
}
