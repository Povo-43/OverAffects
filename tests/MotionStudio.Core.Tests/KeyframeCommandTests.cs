using MotionStudio.Core;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Undo;
using Xunit;

namespace MotionStudio.Core.Tests;

/// <summary>キーフレーム Undo コマンドとアニメーション評価のテスト。</summary>
public class KeyframeCommandTests
{
    [Fact]
    public void KeyframeCommand_Add_InsertsKeyAndUndoRemoves()
    {
        var curve = new AnimationCurve();

        var command = KeyframeCommand.Add(curve, new Keyframe(Time.FromSeconds(1), 5f));
        command.Execute();

        var key = Assert.Single(curve.Keys);
        Assert.Equal(Time.FromSeconds(1), key.Time);
        Assert.Equal(5f, key.Value);

        command.Unexecute();
        Assert.Empty(curve.Keys);
    }

    [Fact]
    public void KeyframeCommand_Remove_DeletesKeyAndUndoRestores()
    {
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.FromSeconds(1), 5f));
        curve.Add(new Keyframe(Time.FromSeconds(2), 10f));

        var command = KeyframeCommand.Remove(curve, curve.Keys[0]);
        command.Execute();

        var key = Assert.Single(curve.Keys);
        Assert.Equal(10f, key.Value);

        command.Unexecute();
        Assert.Equal(2, curve.Keys.Count);
        Assert.Equal(5f, curve.Keys[0].Value);
    }

    [Fact]
    public void KeyframeCommand_Move_ReplacesKeyAndUndoRestores()
    {
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.FromSeconds(1), 5f, Interpolation.Hold));

        var oldKey = curve.Keys[0];
        var command = KeyframeCommand.Move(curve, oldKey, new Keyframe(Time.FromSeconds(3), 7f, Interpolation.Hold));
        command.Execute();

        var key = Assert.Single(curve.Keys);
        Assert.Equal(Time.FromSeconds(3), key.Time);
        Assert.Equal(7f, key.Value);
        Assert.Equal(Interpolation.Hold, key.Interpolation);

        command.Unexecute();

        var restored = Assert.Single(curve.Keys);
        Assert.Equal(oldKey, restored);
    }

    [Fact]
    public void KeyframeCommand_ChangeInterpolation_UpdatesAndUndoRestores()
    {
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.FromSeconds(1), 5f, Interpolation.Linear));

        var oldKey = curve.Keys[0];
        var command = KeyframeCommand.ChangeInterpolation(curve, oldKey, oldKey with { Interpolation = Interpolation.EaseIn });
        command.Execute();

        Assert.Equal(Interpolation.EaseIn, Assert.Single(curve.Keys).Interpolation);

        command.Unexecute();
        Assert.Equal(Interpolation.Linear, Assert.Single(curve.Keys).Interpolation);
    }

    [Fact]
    public void KeyframeCommand_UndoRedoRoundTrip_KeepsKeysSorted()
    {
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.FromSeconds(1), 1f));
        var history = new CommandHistory();

        history.Execute(KeyframeCommand.Add(curve, new Keyframe(Time.FromSeconds(3), 3f)));
        history.Execute(KeyframeCommand.Add(curve, new Keyframe(Time.FromSeconds(2), 2f)));
        Assert.Equal(3, curve.Keys.Count);

        history.Undo();
        Assert.Equal(2, curve.Keys.Count);

        history.Redo();
        Assert.Equal(3, curve.Keys.Count);
        Assert.Equal(new[] { 1f, 2f, 3f }, curve.Keys.Select(k => k.Value));
    }

    [Fact]
    public void PropertyAnimation_GetFloat_EmptyCurveFallsBackToStaticValue()
    {
        var animation = new PropertyAnimation();
        var curve = new AnimationCurve();
        animation.SetCurve("Transform.Position.X", curve);

        // カーブは登録済みだがキーが 1 つもない → 静的な値を使う。
        Assert.Equal(42f, animation.GetFloat("Transform.Position.X", Time.FromSeconds(1), 42f));

        curve.Add(new Keyframe(Time.FromSeconds(1), 7f));
        Assert.Equal(7f, animation.GetFloat("Transform.Position.X", Time.FromSeconds(1), 42f));
        Assert.Equal(7f, animation.GetFloat("Transform.Position.X", Time.FromSeconds(5), 42f));
    }

    [Fact]
    public void Transform_GetMatrixAt_EvaluatesAnimatedPosition()
    {
        var transform = new Transform { Position = new Vector2(10, 20) };
        var animation = new PropertyAnimation();
        var curveX = new AnimationCurve();
        curveX.Add(new Keyframe(Time.FromSeconds(1), 100f));
        curveX.Add(new Keyframe(Time.FromSeconds(3), 200f));
        animation.SetCurve("Transform.Position.X", curveX);
        var curveY = new AnimationCurve();
        curveY.Add(new Keyframe(Time.FromSeconds(1), 50f));
        animation.SetCurve("Transform.Position.Y", curveY);

        // 単一キーの Y は全区間でその値、X は 1 秒前後でクランプ/補間される。
        var before = transform.GetMatrixAt(Time.FromSeconds(0.5), animation);
        Assert.Equal(100f, before.M31);
        Assert.Equal(50f, before.M32);

        var mid = transform.GetMatrixAt(Time.FromSeconds(2), animation);
        Assert.Equal(150f, mid.M31); // 100 → 200 の中間

        var at = transform.GetMatrixAt(Time.FromSeconds(3), animation);
        Assert.Equal(200f, at.M31);
        Assert.Equal(50f, at.M32);
    }

    [Fact]
    public void Transform_GetMatrixAt_KeepsStaticValuesWhenPropertyIsNotAnimated()
    {
        var transform = new Transform
        {
            Position = new Vector2(10, 20),
            RotationDegrees = 90f,
        };
        var animation = new PropertyAnimation();
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.FromSeconds(1), 100f));
        animation.SetCurve("Transform.Position.X", curve);

        // 回転はアニメーションしていないので静的な 90 度が使われる (M21 = -sin, M22 = cos)。
        var matrix = transform.GetMatrixAt(Time.FromSeconds(1), animation);
        Assert.Equal(100f, matrix.M31);
        Assert.Equal(20f, matrix.M32);
        Assert.Equal(-1f, matrix.M21, 3);
        Assert.Equal(0f, matrix.M22, 3);
    }
}
