namespace MotionStudio.Core.Layers;

using MotionStudio.Core.Animation;
using MotionStudio.Core.Effects;
using MotionStudio.Core.Media;
using MotionStudio.Core.Paths;

/// <summary>画像レイヤー。</summary>
public sealed class ImageLayer : Layer
{
    public string? MediaId { get; set; }
    public IMediaSource? Media { get; set; }

    public ImageLayer(string id, string name) : base(id, name) { }
    public override LayerType Type => LayerType.Image;
}

/// <summary>動画レイヤー。</summary>
public sealed class VideoLayer : Layer
{
    public string? MediaId { get; set; }
    public IMediaSource? Media { get; set; }

    /// <summary>動画の再生開始オフセット (素材内のどのフレームから始めるか)。</summary>
    public Time InPoint { get; set; } = Time.Zero;
    /// <summary>動画の再生終了オフセット。</summary>
    public Time OutPoint { get; set; } = Time.FromSeconds(5);
    /// <summary>再生速度倍率。</summary>
    public double Speed { get; set; } = 1.0;
    /// <summary>ループ再生するか。</summary>
    public bool Loop { get; set; }

    public VideoLayer(string id, string name) : base(id, name) { }
    public override LayerType Type => LayerType.Video;
}

/// <summary>音声レイヤー。</summary>
public sealed class AudioLayer : Layer
{
    public string? MediaId { get; set; }
    public IMediaSource? Media { get; set; }
    /// <summary>音量 (0..1)。</summary>
    public float Volume { get; set; } = 1f;
    /// <summary>再生開始オフセット。</summary>
    public Time InPoint { get; set; } = Time.Zero;
    /// <summary>ループ再生。</summary>
    public bool Loop { get; set; }

    public AudioLayer(string id, string name) : base(id, name) { }
    public override LayerType Type => LayerType.Audio;
}

/// <summary>テキストレイヤー。</summary>
public sealed class TextLayer : Layer
{
    public string Content { get; set; } = "Text";
    public string FontFamily { get; set; } = "Inter";
    public float FontSize { get; set; } = 48f;
    public string FillColor { get; set; } = "#FFFFFF";
    public string? StrokeColor { get; set; }
    public float StrokeWidth { get; set; }

    public TextLayer(string id, string name) : base(id, name) { }
    public override LayerType Type => LayerType.Text;
}

/// <summary>図形レイヤー。</summary>
public sealed class ShapeLayer : Layer
{
    public ShapeType ShapeType { get; set; } = ShapeType.Rectangle;
    public string FillColor { get; set; } = "#007ACC";
    public string? StrokeColor { get; set; }
    public float StrokeWidth { get; set; }
    public float SizeX { get; set; } = 100f;
    public float SizeY { get; set; } = 100f;
    public float CornerRadius { get; set; }

    /// <summary>Path 形状の静的な SVG パスデータ (d 属性)。</summary>
    public string PathData { get; set; } = "M 0 0 L 120 0 L 120 80 Z";

    /// <summary>パスモーフィング用キーフレーム (時刻昇順で維持される)。</summary>
    public List<PathDataKeyframe> PathKeyframes { get; } = new();

    public ShapeLayer(string id, string name) : base(id, name) { }
    public override LayerType Type => LayerType.Shape;

    /// <summary>指定時点でのパス形状を評価する (パスキーフレーム間をモーフィング)。</summary>
    public PathGeometrySnapshot GetPathGeometryAt(Time time)
        => PathMorph.Evaluate(PathKeyframes, PathData, time);
}

public enum ShapeType { Rectangle, Ellipse, Line, Polygon, Path }

/// <summary>単色レイヤー。</summary>
public sealed class SolidLayer : Layer
{
    public string Color { get; set; } = "#FFFFFF";
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;

    public SolidLayer(string id, string name) : base(id, name) { }
    public override LayerType Type => LayerType.Solid;
}

/// <summary>ヌルレイヤー (制御用、非表示)。</summary>
public sealed class NullLayer : Layer
{
    public NullLayer(string id, string name) : base(id, name) { }
    public override LayerType Type => LayerType.Null;
}

/// <summary>コンポジションレイヤー (プリコンポーズ)。</summary>
public sealed class CompositionLayer : Layer
{
    public string? CompositionId { get; set; }
    public Composition? Composition { get; set; }

    public CompositionLayer(string id, string name) : base(id, name) { }
    public override LayerType Type => LayerType.Composition;
}

/// <summary>調整レイヤー (下のレイヤー全体にエフェクト適用)。</summary>
public sealed class AdjustmentLayer : Layer
{
    public AdjustmentLayer(string id, string name) : base(id, name) { }
    public override LayerType Type => LayerType.Adjustment;
}
