namespace MotionStudio.Core.Effects;

using MotionStudio.Core.Animation;

/// <summary>外部エフェクトプラグインのメタデータ。</summary>
public sealed class EffectPluginMetadata
{
    public string Name { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Author { get; init; } = string.Empty;
    public string Version { get; init; } = "1.0.0";
    public string Description { get; init; } = string.Empty;
    public EffectType EffectType { get; init; } = EffectType.None;
}

/// <summary>外部エフェクトプラグインターフェース。
/// 外部アセンブリから実装され、MotionStudio.Core を参照して動作する。
/// </summary>
public interface IEffectPlugin
{
    /// <summary>プラグインのメタデータ。</summary>
    EffectPluginMetadata Metadata { get; }

    /// <summary>エフェクトインスタンスを作成する。</summary>
    /// <param name="id">エフェクトの一意 ID。</param>
    /// <param name="name">エフェクト名。</param>
    /// <returns>作成されたエフェクト。</returns>
    Effect CreateEffect(string id, string name);

    /// <summary>このプラグインが提供するパラメータ定義一覧。</summary>
    /// <returns>パラメータ定義。</returns>
    IReadOnlyList<EffectPluginParameterDefinition> GetParameterDefinitions();

    /// <summary>このプラグイン用の UI 定義を取得する（オプション）。</summary>
    /// <returns>UI 定義（未実装時は null）。</returns>
    IEffectPluginUIDefinition? GetUIDefinition();
}

/// <summary>プラグインパラメータ定義。</summary>
public sealed class EffectPluginParameterDefinition
{
    public string Name { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public ParameterType ParameterType { get; init; } = ParameterType.Float;
    public float Min { get; init; } = 0f;
    public float Max { get; init; } = 100f;
    public float DefaultValue { get; init; } = 0f;
}

/// <summary>プラグイン UI 定義。</summary>
public interface IEffectPluginUIDefinition
{
    /// <summary>コントロールの種類 (例: Slider, ColorPicker, Checkbox)。</summary>
    string ControlType { get; }
    /// <summary>コントロールに関連付けるパラメータ名。</summary>
    string ParameterName { get; }
    /// <summary>ラベル。</summary>
    string Label { get; }
}

/// <summary>エフェクトプラグインのエントリポイント属性。</summary>
[System.AttributeUsage(System.AttributeTargets.Class, AllowMultiple = false)]
public sealed class EffectPluginExportAttribute : System.Attribute
{
    public string PluginName { get; init; } = string.Empty;
    public string Author { get; init; } = string.Empty;
    public string Version { get; init; } = "1.0.0";
}

/// <summary>プラグインマニフェスト（プラグインフォルダ内の plugin.json に対応）。</summary>
public sealed class EffectPluginManifest
{
    public string Name { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public string AssemblyName { get; set; } = string.Empty;
    public string EntryPointType { get; set; } = string.Empty;
    public List<string> Dependencies { get; set; } = new();
}
