namespace MotionStudio.Core.Effects;

using MotionStudio.Core.Animation;

/// <summary>エフェクトの種類。</summary>
public enum EffectType
{
    None,
    GaussianBlur,
    Glow,
    DropShadow,
    ColorCorrection,
    BrightnessContrast,
    Saturation,
    Noise,
    Displacement
}

/// <summary>エフェクトの編集可能パラメータ。</summary>
public class EffectParameter
{
    public string Name { get; }
    public string DisplayName { get; }
    public ParameterType ParameterType { get; }
    public float Min { get; }
    public float Max { get; }
    public float DefaultValue { get; }

    private float _value;
    public float Value
    {
        get => _value;
        set => _value = System.Math.Clamp(value, Min, Max);
    }

    public EffectParameter(string name, string displayName, ParameterType type, float min, float max, float defaultValue)
    {
        Name = name;
        DisplayName = displayName;
        ParameterType = type;
        Min = min;
        Max = max;
        DefaultValue = defaultValue;
        _value = System.Math.Clamp(defaultValue, min, max);
    }

    public void Reset() => Value = DefaultValue;
}

public enum ParameterType { Float, Int, Color, Boolean, Vector2 }

/// <summary>エフェクトの基底。ノード形式で管理され、CPU/GPU 処理とキーフレームを持つ。</summary>
public abstract class Effect
{
    protected Effect(string id, string name, EffectType type)
    {
        Id = id;
        Name = name;
        Type = type;
    }

    public string Id { get; }
    public string Name { get; set; }
    public EffectType Type { get; }
    public bool Enabled { get; set; } = true;
    public List<EffectParameter> Parameters { get; } = new();
    public PropertyAnimation Animation { get; } = new(); // パラメータのキーフレームアニメーション

    public TParam GetParameter<TParam>(string name) where TParam : EffectParameter
    {
        var p = Parameters.FirstOrDefault(x => x.Name == name);
        if (p == null) throw new KeyNotFoundException($"パラメータ '{name}' が見つかりません。");
        if (p is not TParam typed) throw new InvalidCastException($"パラメータ '{name}' は {typeof(TParam).Name} ではありません。");
        return typed;
    }
}

public static class EffectRegistry
{
    public static Effect Create(EffectType type, string id, string name)
    {
        return type switch
        {
            EffectType.GaussianBlur => new GaussianBlurEffect(id, name),
            EffectType.Glow => new GlowEffect(id, name),
            EffectType.DropShadow => new DropShadowEffect(id, name),
            EffectType.ColorCorrection => new ColorCorrectionEffect(id, name),
            EffectType.BrightnessContrast => new BrightnessContrastEffect(id, name),
            EffectType.Saturation => new SaturationEffect(id, name),
            EffectType.Noise => new NoiseEffect(id, name),
            EffectType.Displacement => new DisplacementEffect(id, name),
            _ => throw new NotSupportedException($"エフェクトタイプ '{type}' は未実装です。")
        };
    }
}

// ---- 具体エフェクト ----
public sealed class GaussianBlurEffect : Effect
{
    public GaussianBlurEffect(string id, string name) : base(id, name, EffectType.GaussianBlur)
    {
        Parameters.Add(new EffectParameter("Radius", "ぼかし半径", ParameterType.Float, 0, 100, 5));
        Parameters.Add(new EffectParameter("Iterations", "反復回数", ParameterType.Int, 1, 10, 3));
    }
}
public sealed class GlowEffect : Effect
{
    public GlowEffect(string id, string name) : base(id, name, EffectType.Glow)
    {
        Parameters.Add(new EffectParameter("Radius", "グロー半径", ParameterType.Float, 0, 100, 10));
        Parameters.Add(new EffectParameter("Intensity", "強度", ParameterType.Float, 0, 5, 1));
    }
}
public sealed class DropShadowEffect : Effect
{
    public DropShadowEffect(string id, string name) : base(id, name, EffectType.DropShadow)
    {
        Parameters.Add(new EffectParameter("Distance", "距離", ParameterType.Float, 0, 200, 10));
        Parameters.Add(new EffectParameter("Softness", "ソフトネス", ParameterType.Float, 0, 50, 5));
        Parameters.Add(new EffectParameter("Opacity", "不透明度", ParameterType.Float, 0, 1, 0.5f));
    }
}
public sealed class ColorCorrectionEffect : Effect
{
    public ColorCorrectionEffect(string id, string name) : base(id, name, EffectType.ColorCorrection)
    {
        Parameters.Add(new EffectParameter("Gamma", "ガンマ", ParameterType.Float, 0.1f, 3, 1));
        Parameters.Add(new EffectParameter("Gain", "ゲイン", ParameterType.Float, 0, 3, 1));
        Parameters.Add(new EffectParameter("Offset", "オフセット", ParameterType.Float, -1, 1, 0));
    }
}
public sealed class BrightnessContrastEffect : Effect
{
    public BrightnessContrastEffect(string id, string name) : base(id, name, EffectType.BrightnessContrast)
    {
        Parameters.Add(new EffectParameter("Brightness", "明るさ", ParameterType.Float, -1, 1, 0));
        Parameters.Add(new EffectParameter("Contrast", "コントラスト", ParameterType.Float, -1, 1, 0));
    }
}
public sealed class SaturationEffect : Effect
{
    public SaturationEffect(string id, string name) : base(id, name, EffectType.Saturation)
    {
        Parameters.Add(new EffectParameter("Amount", "彩度", ParameterType.Float, -1, 1, 0));
    }
}
public sealed class NoiseEffect : Effect
{
    public NoiseEffect(string id, string name) : base(id, name, EffectType.Noise)
    {
        Parameters.Add(new EffectParameter("Amount", "ノイズ量", ParameterType.Float, 0, 1, 0.1f));
    }
}
public sealed class DisplacementEffect : Effect
{
    public DisplacementEffect(string id, string name) : base(id, name, EffectType.Displacement)
    {
        Parameters.Add(new EffectParameter("Scale", "スケール", ParameterType.Float, 0, 100, 10));
    }
}
