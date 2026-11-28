namespace MotionStudio.Core;

using MotionStudio.Core.Layers;
using MotionStudio.Core.Media;

/// <summary>コンポジション：複数レイヤーを合成する編集単位。</summary>
public sealed class Composition
{
    public string Id { get; }
    public string Name { get; set; }
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public FrameRate FrameRate { get; set; } = FrameRate.Fps30;
    public Time Duration { get; set; } = Time.FromSeconds(10);
    public Color BackgroundColor { get; set; } = Color.Black;

    /// <summary>レイヤー一覧 (描画順序: インデックス小が下/後方、大きが上/前方)。</summary>
    public List<Layer> Layers { get; } = new();

    public Composition(string id, string name)
    {
        Id = id;
        Name = name;
    }

    public Layer AddLayer(Layer layer)
    {
        if (layer == null) throw new ArgumentNullException(nameof(layer));
        layer.Validate();
        Layers.Add(layer);
        return layer;
    }

    public bool RemoveLayer(string layerId) => Layers.RemoveAll(l => l.Id == layerId) > 0;

    public Layer? GetLayer(string layerId) => Layers.FirstOrDefault(l => l.Id == layerId);

    public void MoveLayer(string layerId, int newIndex)
    {
        var layer = GetLayer(layerId) ?? throw new KeyNotFoundException($"レイヤー '{layerId}' が見つかりません。");
        Layers.Remove(layer);
        newIndex = Math.Clamp(newIndex, 0, Layers.Count);
        Layers.Insert(newIndex, layer);
    }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) throw new InvalidOperationException("コンポジション名が必要です。");
        if (Width <= 0 || Height <= 0) throw new InvalidOperationException("解像度は正の値である必要があります。");
        if (Duration <= Time.Zero) throw new InvalidOperationException("Duration は正である必要があります。");
        foreach (var layer in Layers) layer.Validate();
    }
}
