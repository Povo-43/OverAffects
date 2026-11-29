namespace MotionStudio.Core.Undo;

using MotionStudio.Core.Animation;

/// <summary>キーフレーム操作の種類。</summary>
public enum KeyframeChangeKind
{
    /// <summary>キーフレームを追加する。</summary>
    Add,
    /// <summary>キーフレームを削除する。</summary>
    Remove,
    /// <summary>キーフレームを移動する (時間)。</summary>
    Move,
    /// <summary>補間方法を変更する。</summary>
    Interpolation,
}

/// <summary>アニメーションカーブへのキーフレーム操作を Undo 可能にするコマンド。</summary>
public sealed class KeyframeCommand : IUndoCommand
{
    private readonly AnimationCurve _curve;
    private readonly KeyframeChangeKind _kind;
    private readonly Keyframe _key;
    private readonly Time _oldTime;
    private readonly Keyframe _oldKey;
    private readonly string _name;

    /// <summary>キーを追加する。</summary>
    public static KeyframeCommand Add(AnimationCurve curve, Keyframe key)
        => new(curve, KeyframeChangeKind.Add, key, default, default, "キーフレームを追加");

    /// <summary>キーを削除する。</summary>
    public static KeyframeCommand Remove(AnimationCurve curve, Keyframe key)
        => new(curve, KeyframeChangeKind.Remove, key, default, default, "キーフレームを削除");

    /// <summary>キーを移動する。</summary>
    public static KeyframeCommand Move(AnimationCurve curve, Keyframe oldKey, Keyframe newKey)
        => new(curve, KeyframeChangeKind.Move, newKey, oldKey.Time, oldKey, "キーフレームを移動");

    /// <summary>補間方法を変更する。</summary>
    public static KeyframeCommand ChangeInterpolation(AnimationCurve curve, Keyframe oldKey, Keyframe newKey)
        => new(curve, KeyframeChangeKind.Interpolation, newKey, oldKey.Time, oldKey, "補間方法を変更");

    private KeyframeCommand(AnimationCurve curve, KeyframeChangeKind kind, Keyframe key,
        Time oldTime, Keyframe oldKey, string name)
    {
        _curve = curve ?? throw new ArgumentNullException(nameof(curve));
        _kind = kind;
        _key = key;
        _oldTime = oldTime;
        _oldKey = oldKey;
        _name = name;
    }

    public string Name => _name;

    public void Execute()
    {
        switch (_kind)
        {
            case KeyframeChangeKind.Add:
                _curve.Add(_key);
                break;
            case KeyframeChangeKind.Remove:
                _curve.RemoveAt(_key.Time);
                break;
            case KeyframeChangeKind.Move:
                _curve.RemoveAt(_oldTime);
                _curve.Add(_key);
                break;
            case KeyframeChangeKind.Interpolation:
                _curve.RemoveAt(_oldTime);
                _curve.Add(_key);
                break;
        }
    }

    public void Unexecute()
    {
        switch (_kind)
        {
            case KeyframeChangeKind.Add:
                _curve.RemoveAt(_key.Time);
                break;
            case KeyframeChangeKind.Remove:
                _curve.Add(_key);
                break;
            case KeyframeChangeKind.Move:
                _curve.RemoveAt(_key.Time);
                _curve.Add(_oldKey);
                break;
            case KeyframeChangeKind.Interpolation:
                _curve.RemoveAt(_key.Time);
                _curve.Add(_oldKey);
                break;
        }
    }
}
