namespace MotionStudio.Core.Animation;

/// <summary>指定時点におけるアニメーション済み値を読み取る。</summary>
public interface IAnimationReader
{
    float GetFloat(string propertyName, Time time, float defaultValue);
    Vector2 GetVector2(string propertyName, Time time, Vector2 defaultValue);
}

/// <summary>プロパティ名とアニメーションカーブの紐付け。</summary>
public sealed class PropertyAnimation : IAnimationReader
{
    private readonly Dictionary<string, AnimationCurve> _curves = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, AnimationCurve> Curves => _curves;

    public void SetCurve(string propertyName, AnimationCurve curve) => _curves[propertyName] = curve ?? throw new ArgumentNullException(nameof(curve));
    public bool RemoveCurve(string propertyName) => _curves.Remove(propertyName);
    public bool TryGetCurve(string propertyName, out AnimationCurve? curve) => _curves.TryGetValue(propertyName, out curve);

    public float GetFloat(string propertyName, Time time, float defaultValue)
    {
        // 空カーブ (キーを全て削除した状態) は静的な値へフォールバックする。
        if (_curves.TryGetValue(propertyName, out var curve) && curve.Keys.Count > 0)
            return curve.Evaluate(time);
        return defaultValue;
    }

    public Vector2 GetVector2(string propertyName, Time time, Vector2 defaultValue)
    {
        // X/Y は別々のカーブとして保持されることを前提 (例: "Transform.Position.X")
        var x = GetFloat(propertyName + ".X", time, defaultValue.X);
        var y = GetFloat(propertyName + ".Y", time, defaultValue.Y);
        return new Vector2(x, y);
    }
}
