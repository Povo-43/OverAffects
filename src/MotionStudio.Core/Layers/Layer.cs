namespace MotionStudio.Core.Layers;

using MotionStudio.Core;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Effects;
using MotionStudio.Core.Media;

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
