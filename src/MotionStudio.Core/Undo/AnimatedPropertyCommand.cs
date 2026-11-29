namespace MotionStudio.Core.Undo;

using MotionStudio.Core.Animation;
using MotionStudio.Core.Layers;

/// <summary>アニメーション対応プロパティの変更前スナップショット。</summary>
public readonly record struct AnimatedPropertySnapshot(
    float StaticValue,
    bool CurveHadKeys,
    Keyframe? KeyAtTime)
{
    /// <summary>レイヤーの現在状態からスナップショットを取得する。</summary>
    public static AnimatedPropertySnapshot Capture(Layer layer, string propertyPath, Time time)
    {
        var curve = layer.Animation.Curves.GetValueOrDefault(propertyPath);

        // Keyframe は値型なので FirstOrDefault は一致なしでも default (Time=0) を返す。
        // 明示的に時刻一致を探して null と区別する。
        Keyframe? keyAtTime = null;
        if (curve != null)
        {
            foreach (var key in curve.Keys)
            {
                if (key.Time == time)
                {
                    keyAtTime = key;
                    break;
                }
            }
        }

        return new AnimatedPropertySnapshot(
            AnimatedProperties.GetStatic(layer, propertyPath),
            curve is { Keys.Count: > 0 },
            keyAtTime);
    }
}

/// <summary>
/// トランスフォームプロパティの値変更を Undo 可能にするコマンド。
/// プロパティのカーブがキーを持つ場合は指定時刻のキーを追加/更新する
/// (静的な値だけ変えてもプレビューに反映されないため)。
/// </summary>
public sealed class AnimatedPropertyCommand : IUndoCommand
{
    private readonly Layer _layer;
    private readonly string _propertyPath;
    private readonly AnimatedPropertySnapshot _before;
    private readonly float _newValue;
    private readonly Time _time;
    private readonly string _name;

    private AnimatedPropertyCommand(Layer layer, string propertyPath,
        AnimatedPropertySnapshot before, float newValue, Time time, string? name)
    {
        _layer = layer ?? throw new ArgumentNullException(nameof(layer));
        _propertyPath = propertyPath;
        _before = before;
        _newValue = newValue;
        _time = time;
        _name = name ?? $"プロパティを変更: {propertyPath}";
    }

    /// <summary>現在の状態を変更前スナップショットとして保存してコマンドを作成する。</summary>
    public static AnimatedPropertyCommand Create(Layer layer, string propertyPath, float newValue, Time time, string? name = null)
        => new(layer, propertyPath, AnimatedPropertySnapshot.Capture(layer, propertyPath, time), newValue, time, name);

    /// <summary>既に取得済みのスナップショットを指定してコマンドを作成する (ドラッグ等、モデルを先に動かした場合用)。</summary>
    public static AnimatedPropertyCommand Create(Layer layer, string propertyPath,
        AnimatedPropertySnapshot before, float newValue, Time time, string? name = null)
        => new(layer, propertyPath, before, newValue, time, name);

    public string Name => _name;

    public void Execute()
    {
        AnimatedProperties.SetStatic(_layer, _propertyPath, _newValue);

        if (!_before.CurveHadKeys) return;
        var curve = FindCurve();
        if (curve == null) return;

        // 既に同時刻のキーがあれば値だけ差し替え、無ければ新規追加。
        curve.RemoveAt(_time);
        curve.Add(new Keyframe(_time, _newValue, _before.KeyAtTime?.Interpolation ?? Interpolation.Linear));
    }

    public void Unexecute()
    {
        AnimatedProperties.SetStatic(_layer, _propertyPath, _before.StaticValue);

        if (!_before.CurveHadKeys) return;
        var curve = FindCurve();
        if (curve == null) return;

        if (_before.KeyAtTime is { } oldKey)
        {
            curve.RemoveAt(_time);
            curve.Add(oldKey);
        }
        else
        {
            // 編集によって追加されたキーを取り除く。
            curve.RemoveAt(_time);
        }
    }

    private AnimationCurve? FindCurve()
        => _layer.Animation.Curves.GetValueOrDefault(_propertyPath);
}
