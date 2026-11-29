using MotionStudio.Core;
using MotionStudio.Core.Effects;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Undo;
using Xunit;

namespace MotionStudio.Core.Tests;

/// <summary>タイムライン編集 (複製・分割・移動/トリム) のテスト。</summary>
public class TimelineEditingTests
{
    [Fact]
    public void Clone_CopiesTypeSpecificAndCommonState()
    {
        var source = new TextLayer("l1", "Title")
        {
            Content = "Hello",
            FontSize = 32,
            FillColor = "#123456",
            StartTime = Time.FromSeconds(1),
            EndTime = Time.FromSeconds(3),
        };
        source.Transform.Position = new Vector2(10, 20);
        var blur = new GaussianBlurEffect("fx1", "blur");
        blur.GetParameter<EffectParameter>("Radius").Value = 9;
        source.Effects.Add(blur);

        var clone = LayerCloner.Clone(source, "l2", "Title copy");

        var text = Assert.IsType<TextLayer>(clone);
        Assert.Equal("Hello", text.Content);
        Assert.Equal(32f, text.FontSize);
        Assert.Equal("#123456", text.FillColor);
        Assert.Equal(Time.FromSeconds(1), text.StartTime);
        Assert.Equal(Time.FromSeconds(3), text.EndTime);
        Assert.Equal(10f, text.Transform.Position.X);

        var clonedEffect = Assert.IsType<GaussianBlurEffect>(Assert.Single(text.Effects));
        Assert.NotSame(source.Effects[0], clonedEffect);
        Assert.Equal(9f, clonedEffect.GetParameter<EffectParameter>("Radius").Value);
    }

    [Fact]
    public void Clone_SolidKeepsSizeAndColor()
    {
        var source = new SolidLayer("s1", "bg") { Color = "#00FF00", Width = 320, Height = 240 };
        var clone = Assert.IsType<SolidLayer>(LayerCloner.Clone(source));
        Assert.Equal("#00FF00", clone.Color);
        Assert.Equal(320, clone.Width);
        Assert.Equal(240, clone.Height);
    }

    [Fact]
    public void SplitLayerCommand_SplitsAndUndoRestores()
    {
        var composition = new Composition("c", "Comp");
        var layer = new TextLayer("l", "Layer") { StartTime = Time.Zero, EndTime = Time.FromSeconds(4) };
        composition.AddLayer(layer);

        var command = new SplitLayerCommand(composition, layer, Time.FromSeconds(2));
        command.Execute();

        Assert.Equal(2, composition.Layers.Count);
        Assert.Equal(Time.FromSeconds(2), layer.EndTime);
        Assert.Equal(Time.FromSeconds(2), command.Right.StartTime);
        Assert.Equal(Time.FromSeconds(4), command.Right.EndTime);
        Assert.NotSame(layer, command.Right);

        command.Unexecute();

        Assert.Single(composition.Layers);
        Assert.Equal(Time.FromSeconds(4), layer.EndTime);
    }

    [Fact]
    public void DuplicateLayerCommand_InsertsCloneAfterSource()
    {
        var composition = new Composition("c", "Comp");
        var first = new TextLayer("l1", "A");
        var second = new ShapeLayer("l2", "B");
        composition.AddLayer(first);
        composition.AddLayer(second);

        var command = new DuplicateLayerCommand(composition, first);
        command.Execute();

        Assert.Equal(3, composition.Layers.Count);
        Assert.Same(first, composition.Layers[0]);
        Assert.Same(command.Clone, composition.Layers[1]);
        Assert.Same(second, composition.Layers[2]);

        command.Unexecute();
        Assert.Equal(2, composition.Layers.Count);
    }

    [Fact]
    public void LayerTimeCommand_UndoRestoresTimes()
    {
        var layer = new TextLayer("l", "Layer")
        {
            StartTime = Time.FromSeconds(1),
            EndTime = Time.FromSeconds(3),
        };

        var command = new LayerTimeCommand(layer, layer.StartTime, layer.EndTime,
            Time.FromSeconds(2), Time.FromSeconds(5));
        command.Execute();

        Assert.Equal(Time.FromSeconds(2), layer.StartTime);
        Assert.Equal(Time.FromSeconds(5), layer.EndTime);

        command.Unexecute();

        Assert.Equal(Time.FromSeconds(1), layer.StartTime);
        Assert.Equal(Time.FromSeconds(3), layer.EndTime);
    }
}
