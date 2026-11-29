namespace MotionStudio.Rendering.Rendering;

using MotionStudio.Core;
using MotionStudio.Core.Layers;
using MotionStudio.Rendering.Abstractions;
using SkiaSharp;
using System;

/// <summary>
/// SkiaSharp ベースの GPU レンダラー実装。
/// GPU 上でレンダーターゲットを作成し、CPU へのピクセルコピーを最小限に抑える。
/// プラットフォーム固有のグラフィックスコンテキスト（OpenGL/Metal/DirectX）が
/// 利用できない場合は CPU サーフェスにフォールバックする。
/// </summary>
public sealed class GpuRenderer : IGPURenderer
{
    private readonly ILogger _logger;
    private bool _disposed;

    /// <summary>コンストラクタ。</summary>
    /// <param name="logger">ロガー。</param>
    public GpuRenderer(ILogger? logger = null)
    {
        _logger = logger ?? new DebugLogger();

        // プラットフォーム固有のグラフィックスコンテキスト（OpenGL/Metal/DirectX）
        // が利用可能な場合はここで GPU コンテキストを初期化する。
        // 現時点では CPU ベースの FrameBuffer にフォールバックし、
        // GPU 抽象化インターフェース（IGPURenderer）を将来の拡張に備えて残す。
        _logger.Info("GPU レンダラーを初期化しました（CPU フォールバックモード）。");
    }

    /// <summary>GPU が利用可能か。</summary>
    public bool IsGpuAvailable => false;

    /// <summary>GPU 上のレンダーターゲットを作成する。</summary>
    /// <remarks>
    /// 現時点では常に CPU ベースの FrameBuffer を返す。
    /// GPU バックエンドは将来のプラットフォーム固有実装で追加する。
    /// GPU リソースを不用意に CPU メモリへコピーしないよう、
    /// レンダーターゲットは GPU 上に留める設計とする。
    /// </remarks>
    public IRenderTarget? CreateRenderTarget(int width, int height)
    {
        if (width <= 0 || height <= 0) return null;
        return new FrameBuffer(width, height);
    }

    /// <summary>指定したコンポジションを GPU 上でレンダリングする。</summary>
    public IRenderTarget? RenderToGpu(Composition composition, Time time, int width, int height)
    {
        if (composition == null) throw new ArgumentNullException(nameof(composition));

        var target = CreateRenderTarget(width, height);
        if (target == null) return null;

        try
        {
            var canvas = target.Canvas;
            if (canvas == null) return target;

            canvas.Clear(ToSKColor(composition.BackgroundColor));

            var hasSolo = composition.Layers.Any(l => l.IsSolo);
            var activeLayers = composition.Layers
                .Where(l => l.Enabled && l.IsActiveAt(time) && (!hasSolo || l.IsSolo))
                .ToList();

            foreach (var layer in activeLayers)
            {
                try
                {
                    var combinedTransform = ComputeCombinedTransform(layer, time);
                    var skMatrix = ToSKMatrix(combinedTransform);
                    canvas.Save();
                    canvas.SetMatrix(skMatrix);

                    using var paint = new SKPaint { IsAntialias = true };
                    paint.BlendMode = ToSKBlendMode(layer.BlendMode);

                    DrawLayerContent(canvas, layer, time, paint);

                    canvas.Restore();
                }
                catch (Exception ex)
                {
                    _logger.Error($"レイヤー '{layer.Id}' の GPU レンダリングに失敗しました。", ex);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"GPU レンダリングエラー: {ex.Message}");
        }

        return target;
    }

    /// <summary>GPU レンダーターゲットからピクセルデータを読み戻す。</summary>
    public byte[]? ReadPixels(IRenderTarget target)
    {
        if (target is GpuRenderTarget gpuTarget)
        {
            using var image = gpuTarget.Surface?.Snapshot();
            if (image == null) return null;

            using var pixmap = image.PeekPixels();
            if (pixmap == null) return null;

            var data = new byte[pixmap.Width * pixmap.Height * 4];
            var span = pixmap.GetPixelSpan<byte>();
            span.CopyTo(data);
            return data;
        }

        if (target is FrameBuffer frameBuffer)
        {
            return frameBuffer.Pixels;
        }

        return null;
    }

    /// <summary>レイヤーおよび親チェーンから合成トランスフォーム行列を計算する (アニメーション適用済み)。</summary>
    private static Matrix3x2 ComputeCombinedTransform(Layer layer, Time time)
    {
        var parents = new List<Layer>();
        var current = layer.Parent;
        while (current != null)
        {
            parents.Add(current);
            current = current.Parent;
        }
        parents.Reverse();

        var matrix = Matrix3x2.Identity;
        foreach (var parent in parents)
            matrix = matrix * parent.Transform.GetMatrixAt(time, parent.Animation);

        matrix = matrix * layer.Transform.GetMatrixAt(time, layer.Animation);
        return matrix;
    }

    /// <summary>Core.Matrix3x2 を SkiaSharp SKMatrix に変換する。</summary>
    private static SKMatrix ToSKMatrix(Matrix3x2 matrix) =>
        new()
        {
            ScaleX = matrix.M11,
            SkewY = matrix.M12,
            SkewX = matrix.M21,
            ScaleY = matrix.M22,
            TransX = matrix.M31,
            TransY = matrix.M32,
            Persp0 = 0,
            Persp1 = 0,
            Persp2 = 1,
        };

    /// <summary>Core.BlendMode を SkiaSharp SKBlendMode に変換する。</summary>
    private static SKBlendMode ToSKBlendMode(BlendMode blendMode) => blendMode switch
    {
        BlendMode.Normal => SKBlendMode.SrcOver,
        BlendMode.Multiply => SKBlendMode.Modulate,
        BlendMode.Screen => SKBlendMode.Screen,
        BlendMode.Overlay => SKBlendMode.Overlay,
        BlendMode.Darken => SKBlendMode.Darken,
        BlendMode.Lighten => SKBlendMode.Lighten,
        BlendMode.ColorDodge => SKBlendMode.ColorDodge,
        BlendMode.ColorBurn => SKBlendMode.ColorBurn,
        BlendMode.Difference => SKBlendMode.Difference,
        BlendMode.Exclusion => SKBlendMode.Exclusion,
        BlendMode.Hue => SKBlendMode.Hue,
        BlendMode.Saturation => SKBlendMode.Saturation,
        BlendMode.Color => SKBlendMode.Color,
        BlendMode.Luminosity => SKBlendMode.Luminosity,
        _ => SKBlendMode.SrcOver,
    };

    /// <summary>Core.Color を SkiaSharp SKColor に変換する。</summary>
    private static SKColor ToSKColor(Color color) => new(color.R, color.G, color.B, color.A);

    /// <summary>レイヤーの種類に応じた描画内容を描画する。</summary>
    private static void DrawLayerContent(SKCanvas canvas, Layer layer, Time time, SKPaint paint)
    {
        switch (layer.Type)
        {
            case LayerType.Solid:
                var solid = (SolidLayer)layer;
                if (SKColor.Parse(solid.Color) is { } color)
                {
                    paint.Color = color;
                    paint.Style = SKPaintStyle.Fill;
                    canvas.DrawRect(0, 0, solid.Width, solid.Height, paint);
                }
                break;

            case LayerType.Text:
            {
                var text = (TextLayer)layer;
                using var font = new SKFont(SKTypeface.Default, (float)text.FontSize);
                paint.Color = SKColor.Parse(text.FillColor);
                canvas.DrawText(text.Content ?? text.Name, 0, (float)text.FontSize, SKTextAlign.Left, font, paint);
                break;
            }

            case LayerType.Shape:
                var shape = (ShapeLayer)layer;
                paint.Color = SKColor.Parse(shape.FillColor);
                paint.Style = SKPaintStyle.Fill;
                canvas.DrawRect(0, 0, shape.SizeX, shape.SizeY, paint);
                break;

            default:
                paint.Color = new SKColor(0, 122, 204, paint.Color.Alpha);
                canvas.DrawRect(0, 0, 160, 90, paint);
                break;
        }
    }

    /// <summary>リソースを解放する。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    /// <summary>GPU レンダーターゲット（SKSurface ベース）。</summary>
    private sealed class GpuRenderTarget : IRenderTarget
    {
        private readonly SKSurface _surface;

        public GpuRenderTarget(SKSurface surface, int width, int height)
        {
            _surface = surface;
            Width = width;
            Height = height;
            Canvas = surface.Canvas;
            Image = surface.Snapshot();
        }

        public int Width { get; }
        public int Height { get; }
        public SKImage? Image { get; private set; }
        public SKSurface? Surface => _surface;
        public SKCanvas? Canvas { get; }
        public IntPtr NativeHandle => IntPtr.Zero;

        public void Dispose()
        {
            Image?.Dispose();
            _surface.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
