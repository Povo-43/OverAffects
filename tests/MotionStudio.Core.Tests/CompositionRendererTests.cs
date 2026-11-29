using MotionStudio.Core;
using MotionStudio.Core.Layers;
using MotionStudio.Rendering.Rendering;
using SkiaSharp;

namespace MotionStudio.Core.Tests;

/// <summary>
/// レンダリングのスモークテスト。SkiaSharp 3 系の API 移行（SKFont など）が
/// 実行時に壊れていないことを、実際に描画して確認する。
/// </summary>
public class CompositionRendererTests
{
    [Fact]
    public void RenderComposition_DrawsSolidShapeAndText()
    {
        var composition = new Composition("comp", "Preview")
        {
            Width = 320,
            Height = 180,
        };

        composition.AddLayer(new SolidLayer("solid", "Background")
        {
            Color = "#000000",
            Width = 320,
            Height = 180,
        });
        composition.AddLayer(new ShapeLayer("shape", "Box")
        {
            FillColor = "#FF0000",
            SizeX = 120,
            SizeY = 60,
        });
        composition.AddLayer(new TextLayer("text", "Title")
        {
            Content = "OverAffects",
            FontSize = 40,
            FillColor = "#FFFFFF",
        });

        using var renderer = new CompositionRenderer();
        using var image = renderer.RenderComposition(composition, Time.Zero);

        Assert.Equal(320, image.Width);
        Assert.Equal(180, image.Height);

        using var bitmap = SKBitmap.FromImage(image);
        var nonBlackPixels = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.Red > 32 || pixel.Green > 32 || pixel.Blue > 32)
                    nonBlackPixels++;
            }
        }

        // 図形とテキストが実際に描画されていれば、黒背景以外のピクセルが存在する。
        Assert.True(nonBlackPixels > 100, $"Expected rendered content, found {nonBlackPixels} non-black pixels.");
    }
}
