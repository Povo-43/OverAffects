namespace MotionStudio.App.Plugin;

using MotionStudio.Core;
using MotionStudio.Core.Effects;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

/// <summary>
/// 外部エフェクトプラグインのローダー。
/// プラグインフォルダから plugin.json マニフェストとアセンブリを読み込み、
/// [EffectPluginExportAttribute] が付与された IEffectPlugin 実装をインスタンス化する。
/// </summary>
public sealed class EffectPluginLoader : IDisposable
{
    private readonly string _pluginDirectory;
    private readonly List<LoadedPlugin> _plugins = new();
    private readonly List<Assembly> _loadedAssemblies = new();
    private bool _disposed;

    /// <summary>コンストラクタ。</summary>
    /// <param name="pluginDirectory">プラグインフォルダのパス。</param>
    public EffectPluginLoader(string pluginDirectory)
    {
        _pluginDirectory = pluginDirectory ?? throw new ArgumentNullException(nameof(pluginDirectory));
    }

    /// <summary>読み込まれたプラグイン一覧。</summary>
    public IReadOnlyList<EffectPluginMetadata> PluginMetadatas => _plugins.Select(p => p.Metadata).ToList();

    /// <summary>プラグインフォルダからすべてのプラグインを読み込む。</summary>
    public void LoadAll()
    {
        if (!Directory.Exists(_pluginDirectory))
        {
            Directory.CreateDirectory(_pluginDirectory);
            return;
        }

        foreach (var manifestPath in Directory.GetFiles(_pluginDirectory, "plugin.json", SearchOption.AllDirectories))
        {
            try
            {
                LoadPlugin(manifestPath);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"プラグイン読み込みエラー ({manifestPath}): {ex.Message}");
            }
        }
    }

    /// <summary>指定プラグインでエフェクトインスタンスを作成する。</summary>
    /// <param name="pluginName">プラグイン名。</param>
    /// <param name="id">エフェクトの一意 ID。</param>
    /// <param name="name">エフェクト名。</param>
    /// <returns>作成されたエフェクト、または見つからなければ null。</returns>
    public Effect? CreateEffect(string pluginName, string id, string name)
    {
        var plugin = _plugins.FirstOrDefault(p => p.Metadata.Name == pluginName);
        if (plugin == null) return null;
        return plugin.Instance.CreateEffect(id, name);
    }

    /// <summary>指定プラグインのパラメータ定義を取得する。</summary>
    public IReadOnlyList<EffectPluginParameterDefinition>? GetParameterDefinitions(string pluginName)
    {
        var plugin = _plugins.FirstOrDefault(p => p.Metadata.Name == pluginName);
        return plugin?.Instance.GetParameterDefinitions();
    }

    /// <summary>リソースを解放する。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var plugin in _plugins)
        {
            if (plugin.Instance is IDisposable disposable) disposable.Dispose();
        }
        _plugins.Clear();
    }

    private void LoadPlugin(string manifestPath)
    {
        var manifestJson = File.ReadAllText(manifestPath);
        var manifest = JsonSerializer.Deserialize<EffectPluginManifest>(manifestJson)
            ?? throw new InvalidOperationException($"プラグインマニフェストのデシリアライズに失敗: {manifestPath}");

        var pluginDir = Path.GetDirectoryName(manifestPath) ?? string.Empty;
        var assemblyPath = Path.Combine(pluginDir, manifest.AssemblyName);
        if (!File.Exists(assemblyPath))
            throw new FileNotFoundException($"プラグインアセンブリが見つかりません: {assemblyPath}", assemblyPath);

        var assembly = Assembly.LoadFrom(assemblyPath);
        _loadedAssemblies.Add(assembly);

        // [EffectPluginExportAttribute] が付与されたクラスを探す。
        var pluginType = assembly.DefinedTypes
            .FirstOrDefault(t =>
                t.IsClass &&
                !t.IsAbstract &&
                typeof(IEffectPlugin).IsAssignableFrom(t) &&
                t.GetCustomAttribute<EffectPluginExportAttribute>() != null);

        if (pluginType == null)
            throw new InvalidOperationException($"IEffectPlugin 実装が見つかりません: {assemblyPath}");

        var instance = (IEffectPlugin)Activator.CreateInstance(pluginType)!;

        var exportAttr = pluginType.GetCustomAttribute<EffectPluginExportAttribute>()!;
        var metadata = new EffectPluginMetadata
        {
            Name = string.IsNullOrEmpty(exportAttr.PluginName) ? manifest.Name : exportAttr.PluginName,
            DisplayName = manifest.Name,
            Author = exportAttr.Author,
            Version = exportAttr.Version,
            Description = manifest.Dependencies.Count > 0 ? $"依存: {string.Join(", ", manifest.Dependencies)}" : string.Empty,
            EffectType = EffectType.None, // 外部プラグインは汎用エフェクトとして扱う
        };

        _plugins.Add(new LoadedPlugin(manifest, instance, metadata));
    }

    private sealed class LoadedPlugin
    {
        public LoadedPlugin(EffectPluginManifest manifest, IEffectPlugin instance, EffectPluginMetadata metadata)
        {
            Manifest = manifest;
            Instance = instance;
            Metadata = metadata;
        }

        public EffectPluginManifest Manifest { get; }
        public IEffectPlugin Instance { get; }
        public EffectPluginMetadata Metadata { get; }
    }
}
