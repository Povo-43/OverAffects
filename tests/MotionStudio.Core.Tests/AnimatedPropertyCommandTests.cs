using MotionStudio.Core;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Undo;
using Xunit;

namespace MotionStudio.Core.Tests;

/// <summary>アニメーション対応プロパティ変更・レイヤー順序変更・複合コマンドのテスト。</summary>
public class AnimatedPropertyCommandTests
{
    [Fact]
    public void AnimatedPropertyCommand_StaticEdit_ChangesValueAndUndoRestores()
    {
        var layer = new ShapeLayer("l", "Shape");
        layer.Transform.Position = new Vector2(10, 20);
        var time = Time.FromSeconds(1);

        var command = AnimatedPropertyCommand.Create(layer, "Transform.Position.X", 50f, time);
        command.Execute();

        Assert.Equal(50f, layer.Transform.Position.X);
        Assert.Equal(20f, layer.Transform.Position.Y);

        command.Unexecute();
        Assert.Equal(10f, layer.Transform.Position.X);
    }

    [Fact]
    public void AnimatedPropertyCommand_AnimatedEdit_UpsertsKeyAtPlayhead()
    {
        var layer = new ShapeLayer("l", "Shape");
        layer.Transform.Position = new Vector2(0, 0);
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.FromSeconds(1), 0f));
        curve.Add(new Keyframe(Time.FromSeconds(3), 100f));
        layer.Animation.SetCurve("Transform.Position.X", curve);
        var time = Time.FromSeconds(2);

        var command = AnimatedPropertyCommand.Create(layer, "Transform.Position.X", 40f, time);
        command.Execute();

        // 静的な値と、再生ヘッド位置 (2 秒) のキーの両方が更新される。
        Assert.Equal(40f, layer.Transform.Position.X);
        Assert.Equal(3, curve.Keys.Count);
        Assert.Equal(40f, curve.Evaluate(time));
        Assert.Equal(0f, curve.Keys[0].Value);
        Assert.Equal(100f, curve.Keys[2].Value);

        command.Unexecute();

        // 追加されたキーが取り除かれ、静的な値も戻る。
        Assert.Equal(0f, layer.Transform.Position.X);
        Assert.Equal(2, curve.Keys.Count);
    }

    [Fact]
    public void AnimatedPropertyCommand_AnimatedEditExistingKey_UpdatesKeyAndUndoRestoresIt()
    {
        var layer = new ShapeLayer("l", "Shape");
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.FromSeconds(1), 7f, Interpolation.Hold));
        layer.Animation.SetCurve("Transform.Opacity", curve);
        var time = Time.FromSeconds(1);

        var command = AnimatedPropertyCommand.Create(layer, "Transform.Opacity", 0.5f, time);
        command.Execute();

        var key = Assert.Single(curve.Keys);
        Assert.Equal(0.5f, key.Value);
        Assert.Equal(Interpolation.Hold, key.Interpolation); // 補間方法は維持される

        command.Unexecute();

        var restored = Assert.Single(curve.Keys);
        Assert.Equal(7f, restored.Value);
        Assert.Equal(Interpolation.Hold, restored.Interpolation);
    }

    [Fact]
    public void AnimatedPropertyCommand_EmptyCurve_FallsBackToStaticOnly()
    {
        var layer = new ShapeLayer("l", "Shape");
        layer.Animation.SetCurve("Transform.Scale.X", new AnimationCurve());

        var command = AnimatedPropertyCommand.Create(layer, "Transform.Scale.X", 2f, Time.FromSeconds(1));
        command.Execute();

        Assert.Equal(2f, layer.Transform.Scale.X);
        Assert.Empty(layer.Animation.Curves["Transform.Scale.X"].Keys);

        command.Unexecute();
        Assert.Equal(1f, layer.Transform.Scale.X);
    }

    [Fact]
    public void MoveLayerCommand_ReordersLayerAndUndoRestores()
    {
        var composition = new Composition("c", "Comp");
        var bottom = new ShapeLayer("l1", "bottom");
        var middle = new ShapeLayer("l2", "middle");
        var top = new ShapeLayer("l3", "top");
        composition.AddLayer(bottom);
        composition.AddLayer(middle);
        composition.AddLayer(top);

        var command = new MoveLayerCommand(composition, "l1", 2); // 最下面 → 前面へ
        command.Execute();

        Assert.Equal(new[] { "l2", "l3", "l1" }, composition.Layers.Select(l => l.Id));

        command.Unexecute();
        Assert.Equal(new[] { "l1", "l2", "l3" }, composition.Layers.Select(l => l.Id));
    }

    [Fact]
    public void AnimatedPropertyCommand_KeyAtTimeZero_RoundTrips()
    {
        // Time=0・Value=0 のキーは default(Keyframe) と同じ値になるため、
        // 値型の既定値との比較では存在を判定できない (回帰テスト)。
        var layer = new ShapeLayer("l", "Shape");
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.Zero, 0f));
        layer.Animation.SetCurve("Transform.Opacity", curve);

        var command = AnimatedPropertyCommand.Create(layer, "Transform.Opacity", 0.5f, Time.Zero);
        command.Execute();
        Assert.Equal(0.5f, Assert.Single(curve.Keys).Value);

        command.Unexecute();
        var restored = Assert.Single(curve.Keys);
        Assert.Equal(Time.Zero, restored.Time);
        Assert.Equal(0f, restored.Value);
    }

    [Fact]
    public void BatchCommand_UndoRevertsInReverseOrder()
    {
        var layer = new ShapeLayer("l", "Shape");
        layer.Transform.Position = new Vector2(0, 0);

        var moveX = AnimatedPropertyCommand.Create(layer, "Transform.Position.X", 10f, Time.FromSeconds(1));
        var moveY = AnimatedPropertyCommand.Create(layer, "Transform.Position.Y", 20f, Time.FromSeconds(1));
        var batch = new BatchCommand("レイヤーを移動", moveX, moveY);

        batch.Execute();
        Assert.Equal(new Vector2(10, 20), layer.Transform.Position);

        batch.Unexecute();
        Assert.Equal(new Vector2(0, 0), layer.Transform.Position);

        batch.Execute();
        Assert.Equal(new Vector2(10, 20), layer.Transform.Position);
    }
}
