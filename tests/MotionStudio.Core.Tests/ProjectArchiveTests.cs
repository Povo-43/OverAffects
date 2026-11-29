using MotionStudio.Core;
using MotionStudio.Core.Effects;
using MotionStudio.Core.Layers;
using ProjectModel = MotionStudio.Core.Project.Project;
using MotionStudio.Core.Media;
using MotionStudio.Storage;
using Xunit;

namespace MotionStudio.Core.Tests;

/// <summary>
/// .oaffects パッケージ保存/読み込みの往復テスト。
/// UI の「開く/保存」はこの経路を使うため、レイヤー・エフェクト・
/// パラメータが欠落せずに戻ってくることを保証する。
/// </summary>
public class ProjectArchiveTests
{
    [Fact]
    public void SaveThenLoad_RoundTripsLayersEffectsAndParameters()
    {
        var original = new ProjectModel { Name = "RoundTrip" };
        var composition = new Composition("comp_1", "Main Comp") { Width = 640, Height = 360 };
        original.AddComposition(composition);
        original.ActiveComposition = composition;

        var text = new TextLayer("layer_text", "Title")
        {
            Content = "OverAffects",
            FontSize = 42,
            FillColor = "#FF8800",
        };
        text.Transform.Position = new Vector2(120, 80);
        var blur = new GaussianBlurEffect("fx_1", "ぼかし")
        {
            Enabled = false,
        };
        blur.GetParameter<EffectParameter>("Radius").Value = 18;
        text.Effects.Add(blur);

        var shape = new ShapeLayer("layer_shape", "Box")
        {
            ShapeType = ShapeType.Ellipse,
            FillColor = "#00A8FF",
            SizeX = 100,
            SizeY = 60,
        };
        composition.AddLayer(text);
        composition.AddLayer(shape);

        var path = Path.Combine(Path.GetTempPath(), $"overaffects-test-{Guid.NewGuid():N}.oaffects");
        try
        {
            using (var archive = new ProjectArchive())
            {
                archive.SavePackage(original, path);
            }

            Assert.True(File.Exists(path));

            using (var archive = new ProjectArchive())
            {
                var loaded = archive.LoadPackage(path);

                Assert.Equal("RoundTrip", loaded.Name);
                var loadedComposition = Assert.Single(loaded.Compositions);
                Assert.Equal("Main Comp", loadedComposition.Name);
                Assert.Equal(2, loadedComposition.Layers.Count);

                var loadedText = Assert.IsType<TextLayer>(loadedComposition.Layers[0]);
                Assert.Equal("OverAffects", loadedText.Content);
                Assert.Equal(42f, loadedText.FontSize);
                Assert.Equal(120f, loadedText.Transform.Position.X);

                var loadedEffect = Assert.IsType<GaussianBlurEffect>(Assert.Single(loadedText.Effects));
                Assert.False(loadedEffect.Enabled);
                Assert.Equal(18f, loadedEffect.GetParameter<EffectParameter>("Radius").Value);

                var loadedShape = Assert.IsType<ShapeLayer>(loadedComposition.Layers[1]);
                Assert.Equal(ShapeType.Ellipse, loadedShape.ShapeType);
                Assert.Equal(100f, loadedShape.SizeX);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}
