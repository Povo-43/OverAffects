namespace MotionStudio.Core;

/// <summary>3D カメラ。ビュー行列と射影行列を管理する。</summary>
public sealed class Camera3D
{
    public Camera3D() { }

    /// <summary>カメラ位置。</summary>
    public Vector3 Position { get; set; } = new(0, 0, 10);

    /// <summary>注視点。</summary>
    public Vector3 Target { get; set; } = Vector3.Zero;

    /// <summary>上方向。</summary>
    public Vector3 Up { get; set; } = Vector3.UnitY;

    /// <summary>視野角 (ラジアン)。</summary>
    public float FieldOfView { get; set; } = System.MathF.PI / 4f;

    /// <summary>アスペクト比。</summary>
    public float AspectRatio { get; set; } = 16f / 9f;

    /// <summary>ニアクリップ面。</summary>
    public float NearPlane { get; set; } = 0.1f;

    /// <summary>ファークリップ面。</summary>
    public float FarPlane { get; set; } = 1000f;

    /// <summary>ビュー行列を取得する。</summary>
    public Matrix4x4 GetViewMatrix() => Matrix4x4.CreateLookAt(Position, Target, Up);

    /// <summary>射影行列を取得する。</summary>
    public Matrix4x4 GetProjectionMatrix() =>
        Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, AspectRatio, NearPlane, FarPlane);

    /// <summary>ビュー×射影 行列を取得する。</summary>
    public Matrix4x4 GetViewProjectionMatrix() => GetViewMatrix() * GetProjectionMatrix();
}
