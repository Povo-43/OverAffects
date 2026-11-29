namespace MotionStudio.Core.Animation;

using MotionStudio.Core.Layers;

/// <summary>
/// アニメーション対象プロパティパス (例: "Transform.Position.X") と
/// レイヤーの静的な値を相互変換するユーティリティ。
/// </summary>
public static class AnimatedProperties
{
    /// <summary>アニメーション/インスペクター編集の対象となるプロパティパス。</summary>
    public static readonly string[] TransformPaths =
    {
        "Transform.Position.X",
        "Transform.Position.Y",
        "Transform.Scale.X",
        "Transform.Scale.Y",
        "Transform.RotationDegrees",
        "Transform.AnchorPoint.X",
        "Transform.AnchorPoint.Y",
        "Transform.Opacity",
    };

    /// <summary>サポート対象のプロパティパスか。</summary>
    public static bool IsSupported(string propertyPath)
        => Array.IndexOf(TransformPaths, propertyPath) >= 0;

    /// <summary>静的な値を取得する (カーブは考慮しない)。</summary>
    public static float GetStatic(Layer layer, string propertyPath) => propertyPath switch
    {
        "Transform.Position.X" => layer.Transform.Position.X,
        "Transform.Position.Y" => layer.Transform.Position.Y,
        "Transform.Scale.X" => layer.Transform.Scale.X,
        "Transform.Scale.Y" => layer.Transform.Scale.Y,
        "Transform.RotationDegrees" => layer.Transform.RotationDegrees,
        "Transform.AnchorPoint.X" => layer.Transform.AnchorPoint.X,
        "Transform.AnchorPoint.Y" => layer.Transform.AnchorPoint.Y,
        "Transform.Opacity" => layer.Transform.Opacity,
        _ => 0f,
    };

    /// <summary>静的な値を設定する。</summary>
    public static void SetStatic(Layer layer, string propertyPath, float value)
    {
        switch (propertyPath)
        {
            case "Transform.Position.X":
                layer.Transform.Position = new Vector2(value, layer.Transform.Position.Y);
                break;
            case "Transform.Position.Y":
                layer.Transform.Position = new Vector2(layer.Transform.Position.X, value);
                break;
            case "Transform.Scale.X":
                layer.Transform.Scale = new Vector2(value, layer.Transform.Scale.Y);
                break;
            case "Transform.Scale.Y":
                layer.Transform.Scale = new Vector2(layer.Transform.Scale.X, value);
                break;
            case "Transform.RotationDegrees":
                layer.Transform.RotationDegrees = value;
                break;
            case "Transform.AnchorPoint.X":
                layer.Transform.AnchorPoint = new Vector2(value, layer.Transform.AnchorPoint.Y);
                break;
            case "Transform.AnchorPoint.Y":
                layer.Transform.AnchorPoint = new Vector2(layer.Transform.AnchorPoint.X, value);
                break;
            case "Transform.Opacity":
                layer.Transform.Opacity = value;
                break;
        }
    }
}
