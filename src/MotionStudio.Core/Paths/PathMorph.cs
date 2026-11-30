namespace MotionStudio.Core.Paths;

using MotionStudio.Core;

/// <summary>評価済みパス形状 (点列)。描画とモーフィング補間の共通表現。</summary>
public sealed record PathGeometrySnapshot(IReadOnlyList<Vector2> Points, bool IsClosed)
{
    /// <summary>空の形状 (描画対象なし)。</summary>
    public static readonly PathGeometrySnapshot Empty = new(Array.Empty<Vector2>(), false);
}

/// <summary>
/// SVG パスの時間補間 (モーフィング)。
/// 前後キーフレームのパスを等間隔の点列へリサンプリングし、点ごとに補間する。
/// 区分数が異なるパス同士でも常に有効な形状が得られる。
/// </summary>
public static class PathMorph
{
    /// <summary>モーフィング評価で使用する点列の数。</summary>
    public const int SampleCount = 96;

    /// <summary>
    /// パスキーフレーム列を指定時刻で評価する。
    /// キーフレームが無い場合は <paramref name="fallbackPathData"/> を、
    /// 1 個だけの場合はそのパスを返す。
    /// </summary>
    public static PathGeometrySnapshot Evaluate(
        IReadOnlyList<PathDataKeyframe> keyframes, string fallbackPathData, Time time)
    {
        if (keyframes.Count == 0)
        {
            return Sample(ParseOrNull(fallbackPathData)) ?? PathGeometrySnapshot.Empty;
        }

        if (keyframes.Count == 1)
        {
            return Sample(ParseOrNull(keyframes[0].PathData)) ?? PathGeometrySnapshot.Empty;
        }


        // 時刻で挟む前後キーフレームを探す (keyframes は時刻昇順)。
        PathDataKeyframe? before = null;
        PathDataKeyframe? after = null;
        for (var i = 0; i < keyframes.Count; i++)
        {
            if (keyframes[i].Time <= time)
            {
                before = keyframes[i];
            }
            if (after == null && keyframes[i].Time >= time)
            {
                after = keyframes[i];
            }
        }

        if (before == null)
        {
            return Sample(ParseOrNull(keyframes[0].PathData)) ?? PathGeometrySnapshot.Empty;
        }
        if (after == null)
        {
            return Sample(ParseOrNull(keyframes[^1].PathData)) ?? PathGeometrySnapshot.Empty;
        }
        if (ReferenceEquals(before, after))
        {
            return Sample(ParseOrNull(before.PathData)) ?? PathGeometrySnapshot.Empty;
        }

        var from = Sample(ParseOrNull(before.PathData));
        var to = Sample(ParseOrNull(after.PathData));
        if (from == null || to == null)
        {
            return from ?? to ?? PathGeometrySnapshot.Empty;
        }

        var span = (after.Time - before.Time).Ticks;
        var t = span <= 0 ? 1f : System.Math.Clamp((float)((time - before.Time).Ticks / (double)span), 0f, 1f);

        var count = System.Math.Min(from.Points.Count, to.Points.Count);
        var points = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            points[i] = from.Points[i] + (to.Points[i] - from.Points[i]) * t;
        }

        return new PathGeometrySnapshot(points, from.IsClosed && to.IsClosed);
    }

    private static ParsedPathGeometry? ParseOrNull(string? pathData)
    {
        if (string.IsNullOrWhiteSpace(pathData)) return null;
        try
        {
            return SvgPathParser.Parse(pathData);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>パスを弧長に沿って均等にリサンプリングした点列へ変換する。</summary>
    private static PathGeometrySnapshot? Sample(ParsedPathGeometry? geometry)
    {
        if (geometry == null || geometry.Segments.Count == 0) return null;

        // 各区分を細分割して折れ線へ展開する。
        const int StepsPerSegment = 12;
        var flattened = new List<Vector2>(geometry.Segments.Count * StepsPerSegment + 1);
        Vector2 previous = geometry.StartPoint;
        flattened.Add(previous);
        foreach (var segment in geometry.Segments)
        {
            for (var step = 1; step <= StepsPerSegment; step++)
            {
                var t = step / (float)StepsPerSegment;
                flattened.Add(EvaluateCubic(previous, segment, t));
            }
            previous = segment.End;
        }

        // 弧長に沿って均等に SampleCount 点を取り出す。
        var cumulative = new float[flattened.Count];
        var total = 0f;
        for (var i = 1; i < flattened.Count; i++)
        {
            total += (flattened[i] - flattened[i - 1]).Length;
            cumulative[i] = total;
        }

        if (total <= 1e-6f)
        {
            // 全点が同一位置 (ゼロ長パス)。
            var single = new Vector2[SampleCount];
            for (var i = 0; i < SampleCount; i++)
            {
                single[i] = flattened[^1];
            }
            return new PathGeometrySnapshot(single, geometry.IsClosed);
        }

        var sampled = new Vector2[SampleCount];
        var cursor = 0;
        for (var i = 0; i < SampleCount; i++)
        {
            var target = total * i / (SampleCount - 1f);
            while (cursor < cumulative.Length - 2 && cumulative[cursor + 1] < target)
            {
                cursor++;
            }

            var segmentStart = cumulative[cursor];
            var segmentEnd = cumulative[cursor + 1];
            var localT = segmentEnd - segmentStart <= 1e-9f ? 0f : (target - segmentStart) / (segmentEnd - segmentStart);
            sampled[i] = flattened[cursor] + (flattened[cursor + 1] - flattened[cursor]) * localT;
        }

        return new PathGeometrySnapshot(sampled, geometry.IsClosed);
    }

    private static Vector2 EvaluateCubic(Vector2 p0, CubicSegment segment, float t)
    {
        var u = 1f - t;
        return p0 * (u * u * u)
               + segment.Control1 * (3f * u * u * t)
               + segment.Control2 * (3f * u * t * t)
               + segment.End * (t * t * t);
    }
}
