namespace MotionStudio.Core.Paths;

using MotionStudio.Core;

/// <summary>シェイプレイヤーのパスデータ (SVG d 属性) キーフレーム。</summary>
public sealed class PathDataKeyframe
{
    public PathDataKeyframe() { }

    public PathDataKeyframe(Time time, string pathData)
    {
        Time = time;
        PathData = pathData;
    }

    /// <summary>キーの時刻。</summary>
    public Time Time { get; set; }

    /// <summary>SVG パスデータ (d 属性)。</summary>
    public string PathData { get; set; } = string.Empty;
}
