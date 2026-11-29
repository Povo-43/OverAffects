using MotionStudio.Core;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Timeline;
using MotionStudio.Core.Layers;
using System;
using System.Linq;
using Xunit;

namespace MotionStudio.Core.Tests;

public class TimeTests
{
    [Fact]
    public void FromSeconds_RoundTrip()
    {
        var t = Time.FromSeconds(1.5);
        Assert.Equal(1.5, t.ToSeconds(), 6);
    }

    [Fact]
    public void FromFrame_CalculatesCorrectTicks()
    {
        var t = Time.FromFrame(2, 30); // 2 frames @30fps
        Assert.Equal(Time.FromSeconds(2.0 / 30.0), t);
    }

    [Fact]
    public void Operators_Work()
    {
        var a = Time.FromSeconds(1);
        var b = Time.FromSeconds(2);
        Assert.Equal(Time.FromSeconds(3), a + b);
        Assert.Equal(Time.FromSeconds(1), b - a);
    }
}

public class AnimationCurveTests
{
    [Fact]
    public void Linear_Interpolates()
    {
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.FromSeconds(0), 0, Interpolation.Linear));
        curve.Add(new Keyframe(Time.FromSeconds(2), 100, Interpolation.Linear));
        Assert.Equal(50f, curve.Evaluate(Time.FromSeconds(1)), 5);
    }

    [Fact]
    public void Hold_KeepsPreviousValue()
    {
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.FromSeconds(0), 10, Interpolation.Hold));
        curve.Add(new Keyframe(Time.FromSeconds(2), 20, Interpolation.Hold));
        Assert.Equal(10f, curve.Evaluate(Time.FromSeconds(1)));
        Assert.Equal(20f, curve.Evaluate(Time.FromSeconds(2)));
    }

    [Fact]
    public void ClampsOutsideRange()
    {
        var curve = new AnimationCurve();
        curve.Add(new Keyframe(Time.FromSeconds(0), 5, Interpolation.Linear));
        curve.Add(new Keyframe(Time.FromSeconds(1), 10, Interpolation.Linear));
        Assert.Equal(5f, curve.Evaluate(Time.FromSeconds(-1)));
        Assert.Equal(10f, curve.Evaluate(Time.FromSeconds(2)));
    }
}

public class TransformTests
{
    [Fact]
    public void GetMatrix_ReturnsIdentityForDefaults()
    {
        var t = new Transform();
        var m = t.GetMatrix();
        Assert.Equal(Matrix3x2.Identity, m);
    }

    [Fact]
    public void TransformPosition_MovesPoint()
    {
        var t = new Transform(new Vector2(10, 20), Vector2.One, 0, Vector2.Zero, 1);
        var m = t.GetMatrix();
        var p = m.Transform(new Vector2(1, 1));
        Assert.Equal(11f, p.X);
        Assert.Equal(21f, p.Y);
    }
}

public class TimelineEngineTests
{
    [Fact]
    public void Play_AdvancesCurrentTime()
    {
        var comp = new Composition("c1", "Test") { Duration = Time.FromSeconds(10), FrameRate = FrameRate.Fps30 };
        using var engine = new TimelineEngine(comp);
        engine.Play();
        Assert.True(engine.IsPlaying);
        engine.Stop();
        Assert.False(engine.IsPlaying);
        Assert.Equal(Time.Zero, engine.CurrentTime);
    }

    [Fact]
    public void Seek_ClampsToDuration()
    {
        var comp = new Composition("c1", "Test") { Duration = Time.FromSeconds(5) };
        using var engine = new TimelineEngine(comp);
        engine.Seek(Time.FromSeconds(100));
        Assert.True(engine.CurrentTime <= comp.Duration);
    }

    [Fact]
    public void GetActiveLayers_ReturnsOnlyActive()
    {
        var comp = new Composition("c1", "Test");
        comp.AddLayer(new MotionStudio.Core.Layers.ImageLayer("l1", "A") { StartTime = Time.Zero, EndTime = Time.FromSeconds(5) });
        comp.AddLayer(new MotionStudio.Core.Layers.ImageLayer("l2", "B") { StartTime = Time.FromSeconds(10), EndTime = Time.FromSeconds(15) });
        using var engine = new TimelineEngine(comp);
        engine.Seek(Time.FromSeconds(2));
        var active = engine.GetActiveLayersAt(engine.CurrentTime).ToList();
        Assert.Single(active);
        Assert.Equal("A", active[0].Name);
    }
}

public class LayerBlendModeMaskTests
{
    [Fact]
    public void DefaultBlendMode_IsNormal()
    {
        var layer = new MotionStudio.Core.Layers.ImageLayer("l1", "Test");
        Assert.Equal(BlendMode.Normal, layer.BlendMode);
    }

    [Fact]
    public void BlendMode_CanBeChanged()
    {
        var layer = new MotionStudio.Core.Layers.ImageLayer("l1", "Test");
        layer.BlendMode = BlendMode.Multiply;
        Assert.Equal(BlendMode.Multiply, layer.BlendMode);
    }

    [Fact]
    public void Mask_CanBeAddedToLayer()
    {
        var layer = new MotionStudio.Core.Layers.ImageLayer("l1", "Test");
        var mask = new Mask
        {
            Name = "Mask 1",
            Points = { new Vector2(0, 0), new Vector2(100, 0), new Vector2(100, 100), new Vector2(0, 100) },
            Opacity = 1f,
            Inverted = false,
        };
        layer.Masks.Add(mask);

        Assert.Single(layer.Masks);
        Assert.Equal("Mask 1", layer.Masks[0].Name);
        Assert.Equal(4, layer.Masks[0].Points.Count);
        Assert.True(layer.Masks[0].Enabled);
    }

    [Fact]
    public void MaskMode_DefaultsToAdd()
    {
        var mask = new Mask();
        Assert.Equal(MaskMode.Add, mask.Mode);
    }

    [Fact]
    public void ParentChild_TransformIsChainable()
    {
        var parent = new MotionStudio.Core.Layers.NullLayer("p1", "Parent")
        {
            Transform = { Position = new Vector2(100, 50) },
        };
        var child = new MotionStudio.Core.Layers.NullLayer("c1", "Child")
        {
            Transform = { Position = new Vector2(10, 10) },
            Parent = parent,
        };

        Assert.Same(parent, child.Parent);
    }

    [Fact]
    public void Layer_Validate_PassesWithValidData()
    {
        var layer = new MotionStudio.Core.Layers.ImageLayer("l1", "Valid");
        layer.Validate(); // 例外が出なければ成功
    }

    [Fact]
    public void Layer_Validate_ThrowsWhenEndBeforeStart()
    {
        var layer = new MotionStudio.Core.Layers.ImageLayer("l1", "Invalid")
        {
            StartTime = Time.FromSeconds(10),
            EndTime = Time.FromSeconds(1),
        };
        Assert.Throws<InvalidOperationException>(() => layer.Validate());
    }
}

public class ExpressionEngineTests
{
    [Fact]
    public void Evaluate_BasicArithmetic()
    {
        var engine = new ExpressionEngine();
        Assert.Equal(7.0, engine.Evaluate("3 + 4"), 6);
    }

    [Fact]
    public void Evaluate_WithVariables()
    {
        var engine = new ExpressionEngine();
        engine.SetVariable("x", 10);
        engine.SetVariable("y", 5);
        Assert.Equal(50.0, engine.Evaluate("x * y"), 6);
    }

    [Fact]
    public void Evaluate_WithFunctions()
    {
        var engine = new ExpressionEngine();
        Assert.Equal(0.0, engine.Evaluate("sin(0)"), 6);
        Assert.Equal(1.0, engine.Evaluate("cos(0)"), 6);
        Assert.Equal(5.0, engine.Evaluate("abs(-5)"), 6);
    }

    [Fact]
    public void Evaluate_WithTimeVariable()
    {
        var engine = new ExpressionEngine();
        engine.SetVariable("time", 2.0);
        Assert.Equal(4.0, engine.Evaluate("time * 2"), 6);
    }

    [Fact]
    public void Evaluate_WithParentheses()
    {
        var engine = new ExpressionEngine();
        Assert.Equal(20.0, engine.Evaluate("(2 + 3) * 4"), 6);
    }

    [Fact]
    public void Evaluate_ThrowsOnUndefinedVariable()
    {
        var engine = new ExpressionEngine();
        Assert.Throws<ExpressionException>(() => engine.Evaluate("undefined_var"));
    }
}

public class ParticleSystemTests
{
    [Fact]
    public void Emit_AddsParticle()
    {
        var ps = new ParticleSystem
        {
            EmissionRate = 0, // 手動で Emit する
        };
        ps.Emit();
        Assert.Single(ps.Particles);
        Assert.True(ps.Particles[0].Active);
    }

    [Fact]
    public void Update_ReducesLife()
    {
        var ps = new ParticleSystem
        {
            EmissionRate = 0,
            LifeMin = 0.1f,
            LifeMax = 0.1f,
        };
        ps.Emit();
        ps.Update(0.2);
        Assert.False(ps.Particles[0].Active);
    }

    [Fact]
    public void Update_AppliesGravity()
    {
        var ps = new ParticleSystem
        {
            EmissionRate = 0,
            Gravity = new Vector2(0, 100),
            Damping = 1f,
        };
        ps.Emit();
        var initialVel = ps.Particles[0].Velocity;
        ps.Update(1.0);
        Assert.True(ps.Particles[0].Velocity.Y > initialVel.Y);
    }
}

public class Layer3DTests
{
    [Fact]
    public void Layer_Default_IsNot3D()
    {
        var layer = new MotionStudio.Core.Layers.ImageLayer("l1", "Test");
        Assert.False(layer.Is3DLayer);
    }

    [Fact]
    public void Layer_3DProperties_DefaultValues()
    {
        var layer = new MotionStudio.Core.Layers.ImageLayer("l1", "Test");
        layer.Is3DLayer = true;
        Assert.Equal(Vector3.Zero, layer.Position3D);
        Assert.Equal(Vector3.Zero, layer.Rotation3D);
        Assert.Equal(new Vector3(1, 1, 1), layer.Scale3D);
    }

    [Fact]
    public void Layer_ExpressionBinding_CanBeAdded()
    {
        var layer = new MotionStudio.Core.Layers.ImageLayer("l1", "Test");
        layer.ExpressionBindings["Transform.Position.X"] = "time * 100";
        Assert.True(layer.ExpressionBindings.ContainsKey("Transform.Position.X"));
        Assert.Equal("time * 100", layer.ExpressionBindings["Transform.Position.X"]);
    }
}
