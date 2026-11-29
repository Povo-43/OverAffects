namespace MotionStudio.Core.Layers;

using MotionStudio.Core;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Effects;
using MotionStudio.Core.Media;

/// <summary>レイヤーのマスク。パスに基づくクリップ領域を定義する。</summary>
public sealed class Mask
{
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Mask 1";
    /// <summary>マスク形状のポイント (ローカル座標、ポリゴン)。</summary>
    public List<Vector2> Points { get; } = new();
    /// <summary>マスクのフェザー (ぼかし) 量 (ピクセル)。</summary>
    public float Feather { get; set; }
    /// <summary>マスクの不透明度 (0..1)。</summary>
    public float Opacity { get; set; } = 1f;
    /// <summary>マスクを反転させるか (外側を残す)。</summary>
    public bool Inverted { get; set; }
    /// <summary>マスクが有効か。</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>マスクモード: 加算/減算。</summary>
    public MaskMode Mode { get; set; } = MaskMode.Add;
}

/// <summary>マスクの合成モード。</summary>
public enum MaskMode
{
    /// <summary>マスク内部を表示 (加算)。</summary>
    Add,
    /// <summary>マスク内部を非表示 (減算)。</summary>
    Subtract,
    /// <summary>マスクと既存のマスクの交差。</summary>
    Intersect,
    /// <summary>マスクと既存のマスクの差分。</summary>
    Difference,
}

/// <summary>レイヤーの状態フラグ。</summary>
[Flags]
public enum LayerFlags : byte
{
    None = 0,
    Hidden = 1 << 0,   // 非表示
    Locked = 1 << 1,   // ロック (編集不可)
    Solo = 1 << 2,     // ソロ (これ以外非表示扱い)
    Shy = 1 << 3,      // シャイ (通常非表示)
    Guide = 1 << 4,    // ガイドレイヤー (書き出し対象外)
}

/// <summary>レイヤーの基底クラス。</summary>
public abstract class Layer
{
    protected Layer(string id, string name)
    {
        Id = id;
        Name = name;
    }

    public string Id { get; }
    public string Name { get; set; }
    public LayerFlags Flags { get; set; }

    public bool Enabled
    {
        get => !Flags.HasFlag(LayerFlags.Hidden);
        set => Flags = value ? Flags & ~LayerFlags.Hidden : Flags | LayerFlags.Hidden;
    }
    public bool IsLocked => Flags.HasFlag(LayerFlags.Locked);
    public bool IsSolo => Flags.HasFlag(LayerFlags.Solo);

    /// <summary>レイヤー全体の不透明度 (0..1)。</summary>
    public float Opacity { get; set; } = 1f;

    /// <summary>レイヤーの開始・終了時間 (タイムライン上の位置)。</summary>
    public Time StartTime { get; set; } = Time.Zero;
    public Time EndTime { get; set; } = Time.FromSeconds(5);

    /// <summary>親レイヤー (親子変換)。</summary>
    public Layer? Parent { get; set; }

    public Transform Transform { get; } = new();
    public PropertyAnimation Animation { get; } = new();
    public List<Effect> Effects { get; } = new();
    public List<Mask> Masks { get; } = new();

    /// <summary>レイヤー合成時のブレンドモード。</summary>
    public BlendMode BlendMode { get; set; } = BlendMode.Normal;

    /// <summary>3D レイヤーとして有効か。</summary>
    public bool Is3DLayer { get; set; }

    /// <summary>3D 位置 (X, Y, Z)。Z は奥行き。</summary>
    public Vector3 Position3D { get; set; } = Vector3.Zero;

    /// <summary>3D 回転 (X, Y, Z ラジアン)。</summary>
    public Vector3 Rotation3D { get; set; } = Vector3.Zero;

    /// <summary>3D スケール (X, Y, Z)。</summary>
    public Vector3 Scale3D { get; set; } = new(1, 1, 1);

    /// <summary>式ベースプロパティバインディング (プロパティパス -> 数式文字列)。
    /// 例: "Transform.Position.X" -> "sin(time * 2) * 100"。
    /// レンダリング時に式を評価してプロパティに適用する。
    /// </summary>
    public Dictionary<string, string> ExpressionBindings { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>指定時刻でこのレイヤーがアクティブか (開始~終了範囲内)。</summary>
    public bool IsActiveAt(Time time) => time >= StartTime && time <= EndTime;

    public abstract LayerType Type { get; }

    public virtual void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) throw new InvalidOperationException("レイヤー名が必要です。");
        if (EndTime < StartTime) throw new InvalidOperationException("終了時間は開始時間より後である必要があります。");
    }
}

public enum LayerType
{
    Image, Video, Audio, Text, Shape, Solid, Null, Composition, Adjustment
}
