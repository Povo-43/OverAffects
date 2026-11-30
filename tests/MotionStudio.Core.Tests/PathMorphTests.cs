using MotionStudio.Core;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Paths;
using MotionStudio.Core.Undo;
using Xunit;

namespace MotionStudio.Core.Tests;

/// <summary>SVG パスパーサとパスモーフィングのテスト。</summary>
public class PathMorphTests
{
    [Fact]
    public void SvgPathParser_ParsesAbsoluteCommands()
    {
        var geometry = SvgPathParser.Parse("M 10 10 L 110 10 C 160 10 160 110 110 110 Z");

        Assert.Equal(new Vector2(10, 10), geometry.StartPoint);
        Assert.True(geometry.IsClosed);
        Assert.Equal(3, geometry.Segments.Count);

        // L は制御点 = 終点の直線区分へ平坦化される。
        Assert.Equal(new Vector2(110, 10), geometry.Segments[0].End);

        var cubic = geometry.Segments[1];
        Assert.Equal(new Vector2(160, 10), cubic.Control1);
        Assert.Equal(new Vector2(160, 110), cubic.Control2);
        Assert.Equal(new Vector2(110, 110), cubic.End);
    }

    [Fact]
    public void SvgPathParser_ParsesRelativeCommands()
    {
        var geometry = SvgPathParser.Parse("m10 10 l 50 0 l 0 50 z");
        // L + L + Z (始点への閉じ区間)。
        Assert.Equal(3, geometry.Segments.Count);
        Assert.Equal(new Vector2(60, 10), geometry.Segments[0].End);
        Assert.Equal(new Vector2(60, 60), geometry.Segments[1].End);
        Assert.Equal(new Vector2(10, 10), geometry.Segments[2].End);
        Assert.True(geometry.IsClosed);
    }

    [Fact]
    public void SvgPathParser_ParsesCompactNotation()
    {
        // 区切りなし・符号つき・指数表記の混在。
        var geometry = SvgPathParser.Parse("M10-5e-1L2e2,50 300 50Z");
        Assert.True(geometry.IsClosed);
        Assert.Equal(new Vector2(10, -0.5f), geometry.StartPoint);
        Assert.Equal(new Vector2(200, 50), geometry.Segments[0].End);
        Assert.Equal(new Vector2(300, 50), geometry.Segments[1].End);
    }

    [Fact]
    public void SvgPathParser_ParsesQuadraticAndSmooth()
    {
        // Q → 三次ベジェへ変換される。
        var quad = SvgPathParser.Parse("M 0 0 Q 50 100 100 0");
        Assert.Single(quad.Segments);
        var q = quad.Segments[0];
        Assert.InRange(q.Control1.X, 100f / 3f - 0.01f, 100f / 3f + 0.01f);
        Assert.InRange(q.Control1.Y, 200f / 3f - 0.01f, 200f / 3f + 0.01f);
        Assert.InRange(q.Control2.X, 200f / 3f - 0.01f, 200f / 3f + 0.01f);
        Assert.InRange(q.Control2.Y, 200f / 3f - 0.01f, 200f / 3f + 0.01f);

        // T は制御点を反射させる (二次制御点 (150,-100) → 三次 c1 は現在点 + 2/3)。
        var smooth = SvgPathParser.Parse("M 0 0 Q 50 100 100 0 T 200 0");
        Assert.Equal(2, smooth.Segments.Count);
        Assert.InRange(smooth.Segments[1].Control1.X, 133.33f - 0.01f, 133.33f + 0.01f);
        Assert.InRange(smooth.Segments[1].Control1.Y, -66.67f - 0.01f, -66.67f + 0.01f);
    }

    [Fact]
    public void SvgPathParser_ConvertsArcToCubics()
    {
        // 単位円の 1/4 円弧: M 100 0 A 100 100 0 0 1 0 100
        var geometry = SvgPathParser.Parse("M 100 0 A 100 100 0 0 1 0 100");

        Assert.False(geometry.IsClosed);
        var segment = Assert.Single(geometry.Segments);
        Assert.Equal(new Vector2(0, 100), segment.End);

        // 区分中間点が円周上にほぼ乗る。
        var mid = EvaluateAt(geometry.Segments[0], geometry.StartPoint, 0.5f);
        var expected = 100f / System.MathF.Sqrt(2f);
        Assert.InRange(mid.X, expected - 1f, expected + 1f);
        Assert.InRange(mid.Y, expected - 1f, expected + 1f);
    }

    private static Vector2 EvaluateAt(CubicSegment segment, Vector2 start, float t)
    {
        var u = 1f - t;
        return start * (u * u * u)
               + segment.Control1 * (3f * u * u * t)
               + segment.Control2 * (3f * u * t * t)
               + segment.End * (t * t * t);
    }

    [Fact]
    public void PathMorph_InterpolatesBetweenKeyframes()
    {
        var layer = new ShapeLayer("s", "Shape") { ShapeType = ShapeType.Path, PathData = "M 0 0 L 100 0 Z" };
        layer.PathKeyframes.Add(new PathDataKeyframe(Time.FromSeconds(1), "M 0 0 L 100 0 Z"));
        layer.PathKeyframes.Add(new PathDataKeyframe(Time.FromSeconds(3), "M 100 100 L 200 100 Z"));

        var at = layer.GetPathGeometryAt(Time.FromSeconds(2));
        Assert.Equal(PathMorph.SampleCount, at.Points.Count);
        Assert.True(at.IsClosed);

        // 中間時刻で両パスの中間位置になる (先頭点: (0,0) → (100,100))。
        Assert.InRange(at.Points[0].X, 49.9f, 50.1f);
        Assert.InRange(at.Points[0].Y, 49.9f, 50.1f);
    }

    [Fact]
    public void PathMorph_ResamplesPathsWithDifferentSegmentCounts()
    {
        var layer = new ShapeLayer("s", "Shape") { ShapeType = ShapeType.Path, PathData = "M 0 0 L 100 0 Z" };
        layer.PathKeyframes.Add(new PathDataKeyframe(Time.Zero, "M 0 0 L 100 0 Z"));
        layer.PathKeyframes.Add(new PathDataKeyframe(Time.FromSeconds(1), "M 0 0 C 50 0 100 50 100 100 L 50 50 L 0 100 Z"));

        var at = layer.GetPathGeometryAt(Time.FromSeconds(0.5));

        // 区分数が違っても必ず一定点数の有効な形状が返る。
        Assert.Equal(PathMorph.SampleCount, at.Points.Count);
        Assert.All(at.Points, p => Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y)));
    }

    [Fact]
    public void PathMorph_FallsBackToStaticPathData()
    {
        var layer = new ShapeLayer("s", "Shape") { ShapeType = ShapeType.Path, PathData = "M 5 5 L 105 5 Z" };

        var snapshot = layer.GetPathGeometryAt(Time.FromSeconds(1));
        Assert.True(snapshot.IsClosed); // Z で閉じたパス
        Assert.All(snapshot.Points, p => Assert.InRange(p.Y, 5f - 0.001f, 5f + 0.001f));
    }

    [Fact]
    public void PathDataKeyframeCommand_AddAndRemoveRoundTrips()
    {
        var layer = new ShapeLayer("s", "Shape");
        var history = new CommandHistory();

        history.Execute(PathDataKeyframeCommand.Add(layer, new PathDataKeyframe(Time.FromSeconds(2), "M 0 0 L 1 1")));
        history.Execute(PathDataKeyframeCommand.Add(layer, new PathDataKeyframe(Time.FromSeconds(1), "M 0 0 L 2 2")));

        // 時刻昇順に挿入される。
        Assert.Equal(2, layer.PathKeyframes.Count);
        Assert.True(layer.PathKeyframes[0].Time < layer.PathKeyframes[1].Time);

        history.Undo();
        Assert.Single(layer.PathKeyframes);
        Assert.Equal(Time.FromSeconds(2), layer.PathKeyframes[0].Time);

        history.Redo();
        Assert.Equal(2, layer.PathKeyframes.Count);
    }
}
