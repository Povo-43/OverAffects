namespace MotionStudio.Storage.Dtos;

using MotionStudio.Core;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Effects;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>プロジェクトのシリアライズ用 DTO。</summary>
public sealed class ProjectDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = "Untitled";

    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("compositions")]
    public List<CompositionDto> Compositions { get; set; } = new();

    [JsonPropertyName("mediaSources")]
    public List<MediaSourceDto> MediaSources { get; set; } = new();

    [JsonPropertyName("activeCompositionId")]
    public string? ActiveCompositionId { get; set; }
}

/// <summary>コンポジションのシリアライズ用 DTO。</summary>
public sealed class CompositionDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("width")]
    public int Width { get; set; } = 1920;

    [JsonPropertyName("height")]
    public int Height { get; set; } = 1080;

    [JsonPropertyName("frameRate")]
    public FrameRate FrameRate { get; set; } = new(30);

    [JsonPropertyName("duration")]
    public Time Duration { get; set; } = Time.FromSeconds(10);

    [JsonPropertyName("backgroundColor")]
    public Color BackgroundColor { get; set; } = Color.Black;

    [JsonPropertyName("layers")]
    public List<LayerDto> Layers { get; set; } = new();
}

/// <summary>レイヤーのポリモーフィックシリアライズ用 DTO。</summary>
public sealed class LayerDto
{
    [JsonPropertyName("$type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("flags")]
    public byte Flags { get; set; }

    [JsonPropertyName("opacity")]
    public float Opacity { get; set; } = 1f;

    [JsonPropertyName("startTime")]
    public Time StartTime { get; set; } = Time.Zero;

    [JsonPropertyName("endTime")]
    public Time EndTime { get; set; } = Time.FromSeconds(5);

    [JsonPropertyName("parentId")]
    public string? ParentId { get; set; }

    [JsonPropertyName("transform")]
    public TransformDto Transform { get; set; } = new();

    [JsonPropertyName("animation")]
    public PropertyAnimationDto Animation { get; set; } = new();

    [JsonPropertyName("effects")]
    public List<EffectDto> Effects { get; set; } = new();

    /// <summary>レイヤー固有のプロパティ (型ごとに異なる)。</summary>
    [JsonPropertyName("properties")]
    public Dictionary<string, JsonElement> Properties { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>トランスフォームのシリアライズ用 DTO。</summary>
public sealed class TransformDto
{
    [JsonPropertyName("position")]
    public Vector2 Position { get; set; } = Vector2.Zero;

    [JsonPropertyName("scale")]
    public Vector2 Scale { get; set; } = Vector2.One;

    [JsonPropertyName("rotationDegrees")]
    public float RotationDegrees { get; set; }

    [JsonPropertyName("anchorPoint")]
    public Vector2 AnchorPoint { get; set; } = Vector2.Zero;

    [JsonPropertyName("opacity")]
    public float Opacity { get; set; } = 1f;
}

/// <summary>アニメーションカーブ (PropertyAnimation) のシリアライズ用 DTO。</summary>
public sealed class PropertyAnimationDto
{
    [JsonPropertyName("curves")]
    public Dictionary<string, AnimationCurveDto> Curves { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>単一アニメーションカーブのシリアライズ用 DTO。</summary>
public sealed class AnimationCurveDto
{
    [JsonPropertyName("keys")]
    public List<KeyframeDto> Keys { get; set; } = new();
}

/// <summary>キーフレームのシリアライズ用 DTO。</summary>
public sealed class KeyframeDto
{
    [JsonPropertyName("time")]
    public Time Time { get; set; } = Time.Zero;

    [JsonPropertyName("value")]
    public float Value { get; set; }

    [JsonPropertyName("interpolation")]
    public Interpolation Interpolation { get; set; } = Interpolation.Linear;

    [JsonPropertyName("outTangentX")]
    public float OutTangentX { get; set; } = 1f / 3f;

    [JsonPropertyName("outTangentY")]
    public float OutTangentY { get; set; } = 0f;

    [JsonPropertyName("inTangentX")]
    public float InTangentX { get; set; } = 2f / 3f;

    [JsonPropertyName("inTangentY")]
    public float InTangentY { get; set; } = 0f;
}

/// <summary>エフェクトのシリアライズ用 DTO。</summary>
public sealed class EffectDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public EffectType Type { get; set; }

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("parameters")]
    public List<EffectParameterDto> Parameters { get; set; } = new();

    [JsonPropertyName("animation")]
    public PropertyAnimationDto Animation { get; set; } = new();
}

/// <summary>エフェクトパラメータのシリアライズ用 DTO。</summary>
public sealed class EffectParameterDto
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public float Value { get; set; }
}

/// <summary>メディアソースのシリアライズ用 DTO。</summary>
public sealed class MediaSourceDto
{
    [JsonPropertyName("$type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("duration")]
    public Time Duration { get; set; } = Time.Zero;

    [JsonPropertyName("filePath")]
    public string? FilePath { get; set; }

    [JsonPropertyName("pixelWidth")]
    public int PixelWidth { get; set; }

    [JsonPropertyName("pixelHeight")]
    public int PixelHeight { get; set; }

    [JsonPropertyName("frameRate")]
    public double FrameRate { get; set; }

    [JsonPropertyName("sampleRate")]
    public int SampleRate { get; set; }

    [JsonPropertyName("channels")]
    public int Channels { get; set; }
}
