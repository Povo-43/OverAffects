namespace MotionStudio.Rendering.Rendering;

using MotionStudio.Core;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Effects;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Media;
using MotionStudio.Core.Paths;
using MotionStudio.Rendering.Abstractions;

using SkiaSharp;

/// <summary>
/// コンポジションをレンダリングし、レイヤーごとにトランスフォーム・不透明度・エフェクトを適用して描画する。
/// </summary>
public sealed class CompositionRenderer : IDisposable
{
    private readonly ILogger _logger;
    private readonly Func<IMediaSource, SKImage?>? _mediaImageResolver;
    private readonly Func<IMediaSource, Time, SKImage?>? _videoFrameResolver;
    private readonly IVideoFrameCache? _videoFrameCache;
    private readonly ExpressionEngine _expressionEngine = new();
    private bool _disposed;

    /// <summary>コンストラクタ。</summary>
    /// <param name="logger">ロガー（未指定時は既定の DebugLogger）。</param>
    /// <param name="mediaImageResolver">静止画メディアソースから SKImage を解決する関数。</param>
    /// <param name="videoFrameResolver">動画メディアソースの指定時刻フレームを SKImage として解決する関数。</param>
    /// <param name="videoFrameCache">動画フレームキャッシュ（未指定時は内部で新規作成）。</param>
    public CompositionRenderer(
        ILogger? logger = null,
        Func<IMediaSource, SKImage?>? mediaImageResolver = null,
        Func<IMediaSource, Time, SKImage?>? videoFrameResolver = null,
        IVideoFrameCache? videoFrameCache = null)
    {
        _logger = logger ?? new DebugLogger();
        _mediaImageResolver = mediaImageResolver ?? ResolveMediaImageFromFile;
        _videoFrameResolver = videoFrameResolver;
        _videoFrameCache = videoFrameCache;
    }

    /// <summary>コンポジションをレンダリングして SKImage を取得する。</summary>
    /// <param name="composition">描画対象のコンポジション。</param>
    /// <param name="time">描画時刻。</param>
    /// <param name="width">出力幅（未指定時はコンポジション幅）。</param>
    /// <param name="height">出力高さ（未指定時はコンポジション高さ）。</param>
    /// <param name="waveformData">オーディオレイヤーIDごとの波形ピークデータ（0..1、セグメント単位）。</param>
    /// <returns>レンダリング結果の画像。</returns>
    public SKImage RenderComposition(Composition composition, Time time, int? width = null, int? height = null, IDictionary<string, float[]>? waveformData = null)
    {
        if (composition == null) throw new ArgumentNullException(nameof(composition));

        var renderWidth = width ?? composition.Width;
        var renderHeight = height ?? composition.Height;
        if (renderWidth <= 0 || renderHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(composition), "コンポジションの解像度は正の値である必要があります。");

        using var surface = SKSurface.Create(new SKImageInfo(renderWidth, renderHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (surface == null) throw new InvalidOperationException("Skia 画面の作成に失敗しました。");

        var canvas = surface.Canvas;
        canvas.Clear(ToSKColor(composition.BackgroundColor));

        // ソロレイヤーが有効な場合、ソロレイヤーのみ描画対象にする。
        var hasSolo = composition.Layers.Any(l => l.IsSolo);
        var activeLayers = composition.Layers
            .Where(l => l.Enabled && l.IsActiveAt(time) && (!hasSolo || l.IsSolo))
            .ToList();

        // 描画順序：インデックス小が下/後方、大きが上/前方（既にリスト順）。
        foreach (var layer in activeLayers)
        {
            try
            {
                var combinedTransform = ComputeCombinedTransform(layer, time);
                RenderLayer(canvas, layer, time, combinedTransform, waveformData);
            }
            catch (Exception ex)
            {
                _logger.Error($"レイヤー '{layer.Id} ({layer.Name})' のレンダリングに失敗しました。", ex);
            }
        }

        return surface.Snapshot();
    }

    /// <summary>レイヤー単体をレンダリングする。</summary>
    private void RenderLayer(SKCanvas canvas, Layer layer, Time time, SKMatrix combinedTransform, IDictionary<string, float[]>? waveformData = null)
    {
        // 有効不透明度 = レイヤー不透明度 × トランスフォーム不透明度（アニメーション適用）
        var transformOpacity = layer.Transform.GetOpacityAt(time, layer.Animation);
        var opacity = Math.Clamp(layer.Opacity * transformOpacity, 0f, 1f);
        if (opacity <= 0f) return;

        // 式ベースプロパティバインディングを評価して適用。
        if (layer.ExpressionBindings.Count > 0)
        {
            _expressionEngine.SetVariable("time", time.ToSeconds());
            foreach (var binding in layer.ExpressionBindings)
            {
                try
                {
                    var value = _expressionEngine.Evaluate(binding.Value);
                    ApplyExpressionBinding(layer, binding.Key, (float)value);
                }
                catch (Exception ex)
                {
                    _logger.Warn($"式評価エラー ({binding.Key}={binding.Value}): {ex.Message}");
                }
            }

            // 式適用後、不透明度を再計算。
            transformOpacity = layer.Transform.GetOpacityAt(time, layer.Animation);
            opacity = Math.Clamp(layer.Opacity * transformOpacity, 0f, 1f);
            if (opacity <= 0f) return;
        }

        // エフェクトフィルタを構築。
        var effectFilter = BuildEffectFilter(layer, time);

        canvas.Save();
        canvas.SetMatrix(combinedTransform);

        // 3D レイヤーの場合、3D 変換を 2D 投影に近似して適用。
        if (layer.Is3DLayer)
        {
            // Z 奥行きをスケールに反映（簡易的な遠近法）。
            var zScale = 1f / (1f + layer.Position3D.Z * 0.001f);
            canvas.Scale(zScale, zScale);

            // 3D 回転を Z 軸回転に近似（X,Y 回転は 2D では表現困難のため Z のみ適用）。
            canvas.RotateDegrees(layer.Rotation3D.Z * 180f / System.MathF.PI);

            // 3D 位置の X, Y をオフセットとして適用。
            canvas.Translate(layer.Position3D.X * zScale, layer.Position3D.Y * zScale);

            // 3D スケールを適用。
            canvas.Scale(layer.Scale3D.X * zScale, layer.Scale3D.Y * zScale);
        }

        // ブレンドモードを適用。
        var paint = new SKPaint { IsAntialias = true };
        paint.BlendMode = ToSKBlendMode(layer.BlendMode);

        var color = new SKColor(255, 255, 255, (byte)(opacity * 255));
        paint.Color = color;

        // マスクが有効な場合、マスクパスでクリップする。
        var activeMasks = layer.Masks.Where(m => m.Enabled).ToList();
        if (activeMasks.Count > 0)
        {
            using var maskPath = BuildMaskPath(activeMasks, layer);
            canvas.ClipPath(maskPath, SKClipOperation.Intersect, true);
        }

        // エフェクトフィルタがある場合は SaveLayer で囲って適用。
        if (effectFilter != null)
        {
            using var layerPaint = new SKPaint { IsAntialias = true, Color = color, ImageFilter = effectFilter, BlendMode = paint.BlendMode };
            canvas.SaveLayer(layerPaint);
        }

        DrawLayerContent(canvas, layer, time, paint, waveformData);

        if (effectFilter != null)
        {
            canvas.Restore();
        }

        canvas.Restore();
        paint.Dispose();
    }

    /// <summary>レイヤーの種類に応じた描画内容を描画する。</summary>
    private void DrawLayerContent(SKCanvas canvas, Layer layer, Time time, SKPaint paint, IDictionary<string, float[]>? waveformData = null)
    {
        switch (layer.Type)
        {
            case LayerType.Image:
                DrawImageLayer(canvas, (ImageLayer)layer, time, paint);
                break;
            case LayerType.Video:
                DrawVideoLayer(canvas, (VideoLayer)layer, time, paint);
                break;
            case LayerType.Audio:
                DrawAudioLayer(canvas, (AudioLayer)layer, paint, waveformData);
                break;
            case LayerType.Text:
                DrawTextLayer(canvas, (TextLayer)layer, paint);
                break;
            case LayerType.Shape:
                DrawShapeLayer(canvas, (ShapeLayer)layer, time, paint);
                break;
            case LayerType.Solid:
                DrawSolidLayer(canvas, (SolidLayer)layer, paint);
                break;
            case LayerType.Null:
                DrawNullLayer(canvas, (NullLayer)layer, paint);
                break;
            case LayerType.Composition:
                DrawCompositionLayer(canvas, (CompositionLayer)layer, time, paint);
                break;
            case LayerType.Adjustment:
                DrawAdjustmentLayer(canvas, (AdjustmentLayer)layer, paint);
                break;
            default:
                _logger.Warn($"未知のレイヤータイプ: {layer.Type}");
                break;
        }
    }

    private void DrawImageLayer(SKCanvas canvas, ImageLayer layer, Time time, SKPaint paint)
    {
        var image = ResolveLayerImage(layer);
        if (image == null)
        {
            // メディア未解決時はプレースホルダーを描画。
            DrawPlaceholder(canvas, layer, "Image", paint);
            return;
        }

        var rect = new SKRect(0, 0, image.Width, image.Height);
        canvas.DrawImage(image, rect, paint);
    }

    private void DrawVideoLayer(SKCanvas canvas, VideoLayer layer, Time time, SKPaint paint)
    {
        SKImage? image = null;
        if (layer.Media is VideoMediaSource videoMedia)
        {
            if (_videoFrameCache != null)
            {
                image = _videoFrameCache.GetFrame(time);
            }
            else if (_videoFrameResolver != null)
            {
                image = _videoFrameResolver(videoMedia, time);
            }
        }

        if (image == null)
        {
            DrawPlaceholder(canvas, layer, "Video", paint);
            return;
        }

        var rect = new SKRect(0, 0, image.Width, image.Height);
        canvas.DrawImage(image, rect, paint);
    }

    /// <summary>オーディオレイヤーの波形を描画する。</summary>
    private void DrawAudioLayer(SKCanvas canvas, AudioLayer layer, SKPaint paint, IDictionary<string, float[]>? waveformData = null)
    {
        if (waveformData != null && waveformData.TryGetValue(layer.Id, out var peaks) && peaks.Length > 0)
        {
            DrawWaveform(canvas, peaks, paint);
        }
        else
        {
            DrawPlaceholder(canvas, layer, "Audio", paint);
        }
    }

    /// <summary>音声波形ピークデータをキャンバスに描画する。</summary>
    private void DrawWaveform(SKCanvas canvas, float[] peaks, SKPaint paint)
    {
        var width = canvas.LocalClipBounds.Width;
        var height = canvas.LocalClipBounds.Height;
        var centerY = height / 2f;
        var amplitude = height * 0.4f;

        using var path = new SKPath();
        var step = width / Math.Max(peaks.Length - 1, 1);
        var first = true;

        for (var i = 0; i < peaks.Length; i++)
        {
            var x = i * step;
            var p = Math.Clamp(peaks[i], 0f, 1f);
            var yTop = centerY - p * amplitude;
            var yBottom = centerY + p * amplitude;

            if (first)
            {
                path.MoveTo(x, centerY);
                path.LineTo(x, yTop);
                path.MoveTo(x, centerY);
                path.LineTo(x, yBottom);
                first = false;
            }
            else
            {
                // 前のサンプルと接続して連続した波形にする。
                var prevX = (i - 1) * step;
                var prevP = Math.Clamp(peaks[i - 1], 0f, 1f);
                var prevTop = centerY - prevP * amplitude;
                var prevBottom = centerY + prevP * amplitude;
                path.MoveTo(prevX, prevTop);
                path.LineTo(x, yTop);
                path.MoveTo(prevX, prevBottom);
                path.LineTo(x, yBottom);
            }
        }

        paint.Color = new SKColor(0, 200, 255, (byte)(paint.Color.Alpha * 0.8f));
        paint.StrokeWidth = 1;
        paint.Style = SKPaintStyle.Stroke;
        canvas.DrawPath(path, paint);
        paint.Style = SKPaintStyle.Fill;
    }

    private void DrawTextLayer(SKCanvas canvas, TextLayer layer, SKPaint paint)
    {
        var text = string.IsNullOrEmpty(layer.Content) ? layer.Name : layer.Content;

        // SkiaSharp 3.x: text metrics live on SKFont; SKPaint.TextSize/Typeface and the
        // SKPaint-only DrawText overloads were removed.
        using var font = new SKFont(SKTypeface.Default, (float)layer.FontSize);
        paint.IsAntialias = true;

        // 塗りつぶし色。
        if (SKColor.Parse(layer.FillColor) is { } fillColor)
        {
            paint.Color = fillColor.WithAlpha((byte)(paint.Color.Alpha * paint.Color.Alpha / 255));
        }

        // ベースライン位置：テキスト左上を原点とし、フォントサイズ分下げる。
        var x = 0f;
        var y = (float)layer.FontSize;
        canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);

        // ストローク。
        if (!string.IsNullOrEmpty(layer.StrokeColor) && layer.StrokeWidth > 0)
        {
            if (SKColor.Parse(layer.StrokeColor) is { } strokeColor)
            {
                paint.Color = strokeColor;
                paint.StrokeWidth = (float)layer.StrokeWidth;
                paint.Style = SKPaintStyle.Stroke;
                canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);
                paint.Style = SKPaintStyle.Fill;
            }
        }
    }

    private void DrawShapeLayer(SKCanvas canvas, ShapeLayer layer, Time time, SKPaint paint)
    {
        // Path 形状は SVG パスデータ (キーフレーム間はモーフィング) で描画する。
        if (layer.ShapeType == ShapeType.Path)
        {
            DrawPathShape(canvas, layer, layer.GetPathGeometryAt(time), paint);
            return;
        }

        var sizeX = layer.SizeX;
        var sizeY = layer.SizeY;
        var rect = new SKRect(0, 0, sizeX, sizeY);

        // 塗りつぶし。
        if (SKColor.Parse(layer.FillColor) is { } fillColor)
        {
            paint.Color = fillColor;
            paint.Style = SKPaintStyle.Fill;
            switch (layer.ShapeType)
            {
                case ShapeType.Rectangle:
                    canvas.DrawRoundRect(rect, layer.CornerRadius, layer.CornerRadius, paint);
                    break;
                case ShapeType.Ellipse:
                    canvas.DrawOval(rect, paint);
                    break;
                case ShapeType.Line:
                    canvas.DrawLine(0, 0, sizeX, sizeY, paint);
                    break;
                case ShapeType.Polygon:
                case ShapeType.Path:
                default:
                    canvas.DrawRect(rect, paint);
                    break;
            }
        }

        // ストローク。
        if (!string.IsNullOrEmpty(layer.StrokeColor) && layer.StrokeWidth > 0)
        {
            if (SKColor.Parse(layer.StrokeColor) is { } strokeColor)
            {
                paint.Color = strokeColor;
                paint.StrokeWidth = layer.StrokeWidth;
                paint.Style = SKPaintStyle.Stroke;
                switch (layer.ShapeType)
                {
                    case ShapeType.Rectangle:
                        canvas.DrawRoundRect(rect, layer.CornerRadius, layer.CornerRadius, paint);
                        break;
                    case ShapeType.Ellipse:
                        canvas.DrawOval(rect, paint);
                        break;
                    case ShapeType.Line:
                        canvas.DrawLine(0, 0, sizeX, sizeY, paint);
                        break;
                    default:
                        canvas.DrawRect(rect, paint);
                        break;
                }
                paint.Style = SKPaintStyle.Fill;
            }
        }
    }

    /// <summary>Path 形状 (評価済みパス点列) を塗り/ストローク付きで描画する。</summary>
    private void DrawPathShape(SKCanvas canvas, ShapeLayer layer, PathGeometrySnapshot snapshot, SKPaint paint)
    {
        if (snapshot.Points.Count == 0) return;

        using var path = new SKPath { FillType = SKPathFillType.EvenOdd };
        path.MoveTo(snapshot.Points[0].X, snapshot.Points[0].Y);
        for (var i = 1; i < snapshot.Points.Count; i++)
        {
            path.LineTo(snapshot.Points[i].X, snapshot.Points[i].Y);
        }
        if (snapshot.IsClosed)
        {
            path.Close();
        }

        // 塗りつぶし。
        if (SKColor.Parse(layer.FillColor) is { } fillColor)
        {
            paint.Color = fillColor;
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawPath(path, paint);
        }

        // ストローク。
        if (!string.IsNullOrEmpty(layer.StrokeColor) && layer.StrokeWidth > 0
            && SKColor.Parse(layer.StrokeColor) is { } strokeColor)
        {
            paint.Color = strokeColor;
            paint.StrokeWidth = layer.StrokeWidth;
            paint.Style = SKPaintStyle.Stroke;
            canvas.DrawPath(path, paint);
            paint.Style = SKPaintStyle.Fill;
        }
    }

    private void DrawSolidLayer(SKCanvas canvas, SolidLayer layer, SKPaint paint)
    {
        if (SKColor.Parse(layer.Color) is { } color)
        {
            paint.Color = color;
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawRect(0, 0, layer.Width, layer.Height, paint);
        }
        else
        {
            _logger.Warn($"ソリッドレイヤー '{layer.Id}' の色 '{layer.Color}' を解析できませんでした。");
        }
    }

    private void DrawNullLayer(SKCanvas canvas, NullLayer layer, SKPaint paint)
    {
        // ヌルレイヤーは可視コンテンツを持たない（制御用）。
    }

    private void DrawCompositionLayer(SKCanvas canvas, CompositionLayer layer, Time time, SKPaint paint)
    {
        var nested = layer.Composition;
        var nestedImage = default(SKImage?);

        if (nested != null)
        {
            // 入れ子コンポジションを再帰レンダリング。
            nestedImage = RenderComposition(nested, time);
        }
        else if (!string.IsNullOrEmpty(layer.CompositionId))
        {
            _logger.Warn($"コンポジションレイヤー '{layer.Id}' には Composition インスタンスが設定されていません（Id={layer.CompositionId}）。");
        }

        if (nestedImage != null)
        {
            try
            {
                var rect = new SKRect(0, 0, nestedImage.Width, nestedImage.Height);
                canvas.DrawImage(nestedImage, rect, paint);
            }
            finally
            {
                nestedImage.Dispose();
            }
        }
        else
        {
            DrawPlaceholder(canvas, layer, "Precomp", paint);
        }
    }

    private void DrawAdjustmentLayer(SKCanvas canvas, AdjustmentLayer layer, SKPaint paint)
    {
        // 調整レイヤー自身は描画を行わず、下位レイヤーに対してエフェクトを適用する。
        // 本実装では、個別レイヤー描画時にエフェクトフィルタとして適用されるため、
        // ここではログ出力のみ行う。
        if (layer.Effects.Any(e => e.Enabled))
        {
            _logger.Info($"調整レイヤー '{layer.Id}': 有効エフェクト数={layer.Effects.Count(e => e.Enabled)}（下位レイヤーに適用）。");
        }
    }

    private void DrawPlaceholder(SKCanvas canvas, Layer layer, string label, SKPaint paint)
    {
        paint.Color = new SKColor(128, 128, 128, paint.Color.Alpha);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 2;
        canvas.DrawRect(0, 0, 100, 100, paint);

        paint.TextSize = 14;
        paint.Style = SKPaintStyle.Fill;
        paint.Color = new SKColor(200, 200, 200, paint.Color.Alpha);
        canvas.DrawText(label, 10, 55, paint);

        paint.Style = SKPaintStyle.Fill;
    }

    /// <summary>レイヤーに関連付けられた画像を解決する。</summary>
    private SKImage? ResolveLayerImage(Layer layer)
    {
        IMediaSource? media = null;
        switch (layer)
        {
            case ImageLayer imageLayer:
                media = imageLayer.Media;
                break;
            case VideoLayer videoLayer:
                media = videoLayer.Media;
                break;
        }

        if (media == null) return null;
        return _mediaImageResolver(media);
    }

    /// <summary>メディアソースをファイルパスから SKImage に解決する既定処理。</summary>
    private static SKImage? ResolveMediaImageFromFile(IMediaSource media)
    {
        try
        {
            string? filePath = null;
            switch (media)
            {
                case ImageMediaSource imageMedia:
                    filePath = imageMedia.FilePath;
                    break;
                case VideoMediaSource videoMedia:
                    filePath = videoMedia.FilePath;
                    break;
            }

            if (string.IsNullOrEmpty(filePath)) return null;
            var bitmap = SKBitmap.Decode(filePath);
            if (bitmap == null) return null;
            return SKImage.FromBitmap(bitmap);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>レイヤーおよび親チェーンから合成トランスフォーム行列を計算する (アニメーション適用済み)。</summary>
    private SKMatrix ComputeCombinedTransform(Layer layer, Time time)
    {
        // 親のルートから自分へ向かって行列を乗算する。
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
        {
            matrix = matrix * parent.Transform.GetMatrixAt(time, parent.Animation);
        }
        matrix = matrix * layer.Transform.GetMatrixAt(time, layer.Animation);

        return ToSKMatrix(matrix);
    }

    /// <summary>レイヤーの有効エフェクトから Skia 画像フィルタを構築する。</summary>
    private SKImageFilter? BuildEffectFilter(Layer layer, Time time)
    {
        SKImageFilter? filter = null;

        foreach (var effect in layer.Effects.Where(e => e.Enabled))
        {
            try
            {
                switch (effect.Type)
                {
                    case EffectType.GaussianBlur:
                    case EffectType.Glow:
                        {
                            var radiusParam = effect.Parameters.FirstOrDefault(p => p.Name == "Radius");
                            var radius = radiusParam?.Value ?? 5f;
                            if (radius > 0)
                            {
                                var blur = SKImageFilter.CreateBlur(radius, radius);
                                filter = filter == null ? blur : SKImageFilter.CreateCompose(blur, filter);
                            }
                            break;
                        }
                    case EffectType.DropShadow:
                        {
                            // ドロップシャドウはオフセット付きぼかし。ここではぼかしのみフィルタとして適用。
                            var distanceParam = effect.Parameters.FirstOrDefault(p => p.Name == "Distance");
                            var softnessParam = effect.Parameters.FirstOrDefault(p => p.Name == "Softness");
                            var radius = softnessParam?.Value ?? 5f;
                            if (radius > 0)
                            {
                                var blur = SKImageFilter.CreateBlur(radius, radius);
                                filter = filter == null ? blur : SKImageFilter.CreateCompose(blur, filter);
                            }
                            break;
                        }
                    case EffectType.BrightnessContrast:
                    case EffectType.Saturation:
                    case EffectType.ColorCorrection:
                        {
                            var colorMatrix = BuildColorMatrix(effect, time);
                            if (colorMatrix != null)
                            {
                                var cf = SKImageFilter.CreateColorFilter(SKColorFilter.CreateColorMatrix(colorMatrix));
                                filter = filter == null ? cf : SKImageFilter.CreateCompose(cf, filter);
                            }
                            break;
                        }
                    case EffectType.Noise:
                    case EffectType.Displacement:
                    case EffectType.None:
                    default:
                        // 単色フィルタやピクセル単位処理が必要なエフェクトはここではスキップ（ログのみ）。
                        _logger.Info($"エフェクト '{effect.Type}' はこのレンダラではスキップされました。");
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger.Error($"エフェクト '{effect.Type}' のフィルタ構築に失敗しました。", ex);
            }
        }

        return filter;
    }

    /// <summary>カラーエフェクトから SkiaSharp 色行列（4x5 = 20 要素）を構築する。</summary>
    private float[]? BuildColorMatrix(Effect effect, Time time)
    {
        // 識別行列（変更なし）。
        var m = new float[20]
        {
            1, 0, 0, 0, 0,
            0, 1, 0, 0, 0,
            0, 0, 1, 0, 0,
            0, 0, 0, 1, 0,
        };

        switch (effect.Type)
        {
            case EffectType.BrightnessContrast:
            {
                var brightness = effect.Parameters.FirstOrDefault(p => p.Name == "Brightness")?.Value ?? 0f;
                var contrast = effect.Parameters.FirstOrDefault(p => p.Name == "Contrast")?.Value ?? 0f;
                var c = 1f + contrast;
                var t = brightness * 255f;
                m[0] = c;
                m[5] = c;
                m[10] = c;
                m[4] = t;
                m[9] = t;
                m[14] = t;
                return m;
            }
            case EffectType.Saturation:
            {
                var amount = effect.Parameters.FirstOrDefault(p => p.Name == "Amount")?.Value ?? 0f;
                var s = 1f + amount;
                var lumR = 0.2126f;
                var lumG = 0.7152f;
                var lumB = 0.0722f;
                // 輝度加重平均を用いた彩度行列。
                m[0] = lumR + (1f - lumR) * s;
                m[1] = lumG * (1f - s);
                m[2] = lumB * (1f - s);
                m[5] = lumR * (1f - s);
                m[6] = lumG + (1f - lumG) * s;
                m[7] = lumB * (1f - s);
                m[10] = lumR * (1f - s);
                m[11] = lumG * (1f - s);
                m[12] = lumB + (1f - lumB) * s;
                return m;
            }
            case EffectType.ColorCorrection:
            {
                var gain = effect.Parameters.FirstOrDefault(p => p.Name == "Gain")?.Value ?? 1f;
                var offset = effect.Parameters.FirstOrDefault(p => p.Name == "Offset")?.Value ?? 0f;
                m[0] = gain;
                m[5] = gain;
                m[10] = gain;
                m[4] = offset * 255f;
                m[9] = offset * 255f;
                m[14] = offset * 255f;
                return m;
            }
            default:
                return null;
        }
    }

    /// <summary>Core.Color を SkiaSharp SKColor に変換する。</summary>
    public static SKColor ToSKColor(Color color)
    {
        return new SKColor(color.R, color.G, color.B, color.A);
    }

    /// <summary>Core.Matrix3x2 を SkiaSharp SKMatrix に変換する。</summary>
    public static SKMatrix ToSKMatrix(Matrix3x2 matrix)
    {
        return new SKMatrix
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
    }

    /// <summary>リソースを解放する。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _videoFrameCache?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>式バインディングをレイヤープロパティに適用する。</summary>
    private static void ApplyExpressionBinding(Layer layer, string propertyPath, float value)
    {
        var parts = propertyPath.Split('.');

        if (parts.Length >= 2 && parts[0].Equals("transform", StringComparison.OrdinalIgnoreCase))
        {
            switch (parts[1].ToLowerInvariant())
            {
                case "position":
                    if (parts.Length >= 3)
                    {
                        var pos = layer.Transform.Position;
                        if (parts[2].Equals("x", StringComparison.OrdinalIgnoreCase))
                            layer.Transform.Position = new Vector2(value, pos.Y);
                        else if (parts[2].Equals("y", StringComparison.OrdinalIgnoreCase))
                            layer.Transform.Position = new Vector2(pos.X, value);
                    }
                    break;
                case "scale":
                    if (parts.Length >= 3)
                    {
                        var scale = layer.Transform.Scale;
                        if (parts[2].Equals("x", StringComparison.OrdinalIgnoreCase))
                            layer.Transform.Scale = new Vector2(value, scale.Y);
                        else if (parts[2].Equals("y", StringComparison.OrdinalIgnoreCase))
                            layer.Transform.Scale = new Vector2(scale.X, value);
                    }
                    break;
                case "rotationdegrees":
                    layer.Transform.RotationDegrees = value;
                    break;
                case "opacity":
                    layer.Transform.Opacity = value;
                    break;
            }
        }
        else if (parts.Length == 1)
        {
            switch (parts[0].ToLowerInvariant())
            {
                case "opacity":
                    layer.Opacity = value;
                    break;
            }
        }
        else if (parts.Length >= 3)
        {
            switch (parts[0].ToLowerInvariant())
            {
                case "position3d":
                    if (parts[2].Equals("x", StringComparison.OrdinalIgnoreCase))
                        layer.Position3D = new Vector3(value, layer.Position3D.Y, layer.Position3D.Z);
                    else if (parts[2].Equals("y", StringComparison.OrdinalIgnoreCase))
                        layer.Position3D = new Vector3(layer.Position3D.X, value, layer.Position3D.Z);
                    else if (parts[2].Equals("z", StringComparison.OrdinalIgnoreCase))
                        layer.Position3D = new Vector3(layer.Position3D.X, layer.Position3D.Y, value);
                    break;
                case "rotation3d":
                    if (parts[2].Equals("x", StringComparison.OrdinalIgnoreCase))
                        layer.Rotation3D = new Vector3(value, layer.Rotation3D.Y, layer.Rotation3D.Z);
                    else if (parts[2].Equals("y", StringComparison.OrdinalIgnoreCase))
                        layer.Rotation3D = new Vector3(layer.Rotation3D.X, value, layer.Rotation3D.Z);
                    else if (parts[2].Equals("z", StringComparison.OrdinalIgnoreCase))
                        layer.Rotation3D = new Vector3(layer.Rotation3D.X, layer.Rotation3D.Y, value);
                    break;
                case "scale3d":
                    if (parts[2].Equals("x", StringComparison.OrdinalIgnoreCase))
                        layer.Scale3D = new Vector3(value, layer.Scale3D.Y, layer.Scale3D.Z);
                    else if (parts[2].Equals("y", StringComparison.OrdinalIgnoreCase))
                        layer.Scale3D = new Vector3(layer.Scale3D.X, value, layer.Scale3D.Z);
                    else if (parts[2].Equals("z", StringComparison.OrdinalIgnoreCase))
                        layer.Scale3D = new Vector3(layer.Scale3D.X, layer.Scale3D.Y, value);
                    break;
            }
        }
    }

    /// <summary>Core.BlendMode を SkiaSharp SKBlendMode に変換する。</summary>
    private static SKBlendMode ToSKBlendMode(BlendMode blendMode)
    {
        return blendMode switch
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
    }

    /// <summary>有効マスクから SkiaSharp パスを構築する。</summary>
    private static SKPath BuildMaskPath(IReadOnlyList<Mask> masks, Layer layer)
    {
        var path = new SKPath();
        var first = true;

        foreach (var mask in masks)
        {
            if (mask.Points.Count < 2) continue;

            using var subPath = new SKPath();
            subPath.MoveTo(mask.Points[0].X, mask.Points[0].Y);
            for (var i = 1; i < mask.Points.Count; i++)
                subPath.LineTo(mask.Points[i].X, mask.Points[i].Y);
            subPath.Close();

            if (first)
            {
                path.AddPath(subPath);
                first = false;
            }
            else
            {
                // モードに応じて結合。
                switch (mask.Mode)
                {
                    case MaskMode.Add:
                        path.AddPath(subPath);
                        break;
                    case MaskMode.Subtract:
                        // 減算は Skia の ClipPath 演算で個別に適用する方が適切。
                        // ここではパスを反転方向で追加する簡易実装。
                        break;
                    case MaskMode.Intersect:
                    case MaskMode.Difference:
                        break;
                }
            }
        }

        return path;
    }
}
