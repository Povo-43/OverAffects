namespace MotionStudio.Core;

using MotionStudio.Core.Animation;

/// <summary>
/// レイヤーのトランスフォーム。位置・スケール・回転・アンカーポイント・不透明度を持ち、
/// 各プロパティは時間(ticks)に応じてアニメーションしうる。
/// </summary>
public sealed class Transform
{
    public Transform() { }

    public Transform(Vector2 position, Vector2 scale, float rotationDegrees, Vector2 anchorPoint, float opacity)
    {
        Position = position;
        Scale = scale;
        RotationDegrees = rotationDegrees;
        AnchorPoint = anchorPoint;
        Opacity = opacity;
    }

    public Vector2 Position { get; set; } = Vector2.Zero;
    public Vector2 Scale { get; set; } = Vector2.One;
    public float RotationDegrees { get; set; }
    public Vector2 AnchorPoint { get; set; } = Vector2.Zero;
    public float Opacity { get; set; } = 1f;

    /// <summary>レイヤーのローカル空間から親(コンポジション)空間への変換行列を取得。</summary>
    public Matrix3x2 GetMatrix()
    {
        var translateToAnchor = Matrix3x2.CreateTranslation(new Vector2(-AnchorPoint.X, -AnchorPoint.Y));
        var scale = Matrix3x2.CreateScale(Scale);
        var rotate = Matrix3x2.CreateRotation(System.MathF.PI / 180f * RotationDegrees);
        var translate = Matrix3x2.CreateTranslation(Position);
        return translateToAnchor * scale * rotate * translate;
    }

    /// <summary>
    /// 指定時点での有効変換行列を取得。アニメーションカーブが登録されている
    /// プロパティはカーブ評価値を、それ以外は静的な値を使用する。
    /// </summary>
    public Matrix3x2 GetMatrixAt(Time time, IAnimationReader? animation = null)
    {
        if (animation == null) return GetMatrix();

        var position = new Vector2(
            animation.GetFloat("Transform.Position.X", time, Position.X),
            animation.GetFloat("Transform.Position.Y", time, Position.Y));
        var scale = new Vector2(
            animation.GetFloat("Transform.Scale.X", time, Scale.X),
            animation.GetFloat("Transform.Scale.Y", time, Scale.Y));
        var rotationDegrees = animation.GetFloat("Transform.RotationDegrees", time, RotationDegrees);
        var anchorPoint = new Vector2(
            animation.GetFloat("Transform.AnchorPoint.X", time, AnchorPoint.X),
            animation.GetFloat("Transform.AnchorPoint.Y", time, AnchorPoint.Y));

        var translateToAnchor = Matrix3x2.CreateTranslation(new Vector2(-anchorPoint.X, -anchorPoint.Y));
        var scaleMatrix = Matrix3x2.CreateScale(scale);
        var rotate = Matrix3x2.CreateRotation(System.MathF.PI / 180f * rotationDegrees);
        var translate = Matrix3x2.CreateTranslation(position);
        return translateToAnchor * scaleMatrix * rotate * translate;
    }

    /// <summary>指定時点での有効不透明度 (0..1)。アニメーション適用済み。</summary>
    public float GetOpacityAt(Time time, IAnimationReader? animation = null) =>
        animation?.GetFloat("Transform.Opacity", time, Opacity) ?? Opacity;
}
