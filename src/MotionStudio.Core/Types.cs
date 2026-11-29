namespace MotionStudio.Core;

/// <summary>2 次元ベクトル。</summary>
public readonly record struct Vector2(float X, float Y)
{
    public static readonly Vector2 Zero = new(0, 0);
    public static readonly Vector2 One = new(1, 1);

    public float Length => MathF.Sqrt(X * X + Y * Y);
    public Vector2 Normalized()
    {
        var len = Length;
        return len > 0 ? new(X / len, Y / len) : Zero;
    }

    public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vector2 operator *(Vector2 a, float s) => new(a.X * s, a.Y * s);
    public static Vector2 operator /(Vector2 a, float s) => s == 0 ? Zero : new(a.X / s, a.Y / s);
}

/// <summary>2 次元アフィン変換行列 (3x2)。</summary>
public readonly record struct Matrix3x2(
    float M11, float M12,
    float M21, float M22,
    float M31, float M32)
{
    public static readonly Matrix3x2 Identity = new(1, 0, 0, 1, 0, 0);

    public static Matrix3x2 CreateTranslation(Vector2 position) =>
        new(1, 0, 0, 1, position.X, position.Y);

    public static Matrix3x2 CreateScale(Vector2 scale) =>
        new(scale.X, 0, 0, scale.Y, 0, 0);

    public static Matrix3x2 CreateRotation(float radians)
    {
        var c = MathF.Cos(radians);
        var s = MathF.Sin(radians);
        return new(c, s, -s, c, 0, 0);
    }

    public static Matrix3x2 operator *(Matrix3x2 a, Matrix3x2 b) =>
        new(
            a.M11 * b.M11 + a.M12 * b.M21,
            a.M11 * b.M12 + a.M12 * b.M22,
            a.M21 * b.M11 + a.M22 * b.M21,
            a.M21 * b.M12 + a.M22 * b.M22,
            a.M31 * b.M11 + a.M32 * b.M21 + b.M31,
            a.M31 * b.M12 + a.M32 * b.M22 + b.M32);

    public Vector2 Transform(Vector2 point) =>
        new(
            point.X * M11 + point.Y * M21 + M31,
            point.X * M12 + point.Y * M22 + M32);

    public bool TryInvert(out Matrix3x2 inverse)
    {
        var det = M11 * M22 - M12 * M21;
        if (MathF.Abs(det) < 1e-6f)
        {
            inverse = Identity;
            return false;
        }
        var invDet = 1f / det;
        inverse = new(
            M22 * invDet, -M12 * invDet,
            -M21 * invDet, M11 * invDet,
            (M32 * M21 - M31 * M22) * invDet,
            (M31 * M12 - M32 * M11) * invDet);
        return true;
    }
}

/// <summary>矩形。</summary>
public readonly record struct Rect(float X, float Y, float Width, float Height)
{
    public static readonly Rect Zero = new(0, 0, 0, 0);
    public float Left => X;
    public float Top => Y;
    public float Right => X + Width;
    public float Bottom => Y + Height;
    public Vector2 Center => new(X + Width * 0.5f, Y + Height * 0.5f);
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public bool Contains(Vector2 point) =>
        point.X >= X && point.X <= Right && point.Y >= Y && point.Y <= Bottom;
}

/// <summary>RGBA 色。</summary>
public readonly record struct Color(byte R, byte G, byte B, byte A)
{
    public static Color Black => new(0, 0, 0, 255);
    public static Color White => new(255, 255, 255, 255);
    public static Color Transparent => new(0, 0, 0, 0);
}

/// <summary>レイヤー合成時のブレンドモード。</summary>
public enum BlendMode
{
    /// <summary>通常合成 (ソースオーバー)。</summary>
    Normal,
    /// <summary>乗算。</summary>
    Multiply,
    /// <summary>スクリーン。</summary>
    Screen,
    /// <summary>オーバーレイ。</summary>
    Overlay,
    /// <strong>暗色。</strong>
    Darken,
    /// <summary>明色。</summary>
    Lighten,
    /// <summary>色乗算 (カラーダッジ)。</summary>
    ColorDodge,
    /// <summary>色焼き込み (カラーバーン)。</summary>
    ColorBurn,
    /// <summary>差分の絶対値。</summary>
    Difference,
    /// <summary>除外。</summary>
    Exclusion,
    /// <summary>色相。</summary>
    Hue,
    /// <summary>彩度。</summary>
    Saturation,
    /// <summary>カラー。</summary>
    Color,
    /// <summary>輝度。</summary>
    Luminosity,
}
