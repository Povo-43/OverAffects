namespace MotionStudio.Core.Layers;

using MotionStudio.Core.Animation;
using MotionStudio.Core.Effects;

/// <summary>
/// レイヤーを種類と内容を保ったまま複製するユーティリティ。
/// 複製 (Ctrl+D)・分割・プリコンポーズなど、タイムライン編集の土台になる。
/// </summary>
public static class LayerCloner
{
    /// <summary>レイヤーを複製する。</summary>
    /// <param name="source">複製元。</param>
    /// <param name="newId">新しい Id (未指定で自動生成)。</param>
    /// <param name="newName">新しい名前 (未指定で元の名前)。</param>
    public static Layer Clone(Layer source, string? newId = null, string? newName = null)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));

        var clone = CreateInstance(source, newId ?? NewId(), newName ?? source.Name);
        CopyCommon(source, clone);
        CopyTypeSpecific(source, clone);
        return clone;
    }

    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    private static Layer CreateInstance(Layer source, string id, string name) => source.Type switch
    {
        LayerType.Image => new ImageLayer(id, name),
        LayerType.Video => new VideoLayer(id, name),
        LayerType.Audio => new AudioLayer(id, name),
        LayerType.Text => new TextLayer(id, name),
        LayerType.Shape => new ShapeLayer(id, name),
        LayerType.Solid => new SolidLayer(id, name),
        LayerType.Null => new NullLayer(id, name),
        LayerType.Composition => new CompositionLayer(id, name),
        LayerType.Adjustment => new AdjustmentLayer(id, name),
        _ => throw new NotSupportedException($"レイヤー種別 '{source.Type}' は複製できません。"),
    };

    private static void CopyCommon(Layer source, Layer clone)
    {
        clone.Name = source.Name;
        clone.Flags = source.Flags;
        clone.Opacity = source.Opacity;
        clone.StartTime = source.StartTime;
        clone.EndTime = source.EndTime;
        clone.Parent = source.Parent;
        clone.BlendMode = source.BlendMode;
        clone.Is3DLayer = source.Is3DLayer;
        clone.Position3D = source.Position3D;
        clone.Rotation3D = source.Rotation3D;
        clone.Scale3D = source.Scale3D;

        clone.Transform.Position = source.Transform.Position;
        clone.Transform.Scale = source.Transform.Scale;
        clone.Transform.RotationDegrees = source.Transform.RotationDegrees;
        clone.Transform.AnchorPoint = source.Transform.AnchorPoint;
        clone.Transform.Opacity = source.Transform.Opacity;

        foreach (var pair in source.Animation.Curves)
            clone.Animation.SetCurve(pair.Key, CloneCurve(pair.Value));

        foreach (var effect in source.Effects)
            clone.Effects.Add(CloneEffect(effect));

        foreach (var mask in source.Masks)
            clone.Masks.Add(CloneMask(mask));

        foreach (var pair in source.ExpressionBindings)
            clone.ExpressionBindings[pair.Key] = pair.Value;
    }

    private static void CopyTypeSpecific(Layer source, Layer clone)
    {
        switch (source, clone)
        {
            case (ImageLayer s, ImageLayer c):
                c.MediaId = s.MediaId;
                c.Media = s.Media;
                break;
            case (VideoLayer s, VideoLayer c):
                c.MediaId = s.MediaId;
                c.Media = s.Media;
                c.InPoint = s.InPoint;
                c.OutPoint = s.OutPoint;
                c.Speed = s.Speed;
                c.Loop = s.Loop;
                break;
            case (AudioLayer s, AudioLayer c):
                c.MediaId = s.MediaId;
                c.Media = s.Media;
                c.Volume = s.Volume;
                c.InPoint = s.InPoint;
                c.Loop = s.Loop;
                break;
            case (TextLayer s, TextLayer c):
                c.Content = s.Content;
                c.FontFamily = s.FontFamily;
                c.FontSize = s.FontSize;
                c.FillColor = s.FillColor;
                c.StrokeColor = s.StrokeColor;
                c.StrokeWidth = s.StrokeWidth;
                break;
            case (ShapeLayer s, ShapeLayer c):
                c.ShapeType = s.ShapeType;
                c.FillColor = s.FillColor;
                c.StrokeColor = s.StrokeColor;
                c.StrokeWidth = s.StrokeWidth;
                c.SizeX = s.SizeX;
                c.SizeY = s.SizeY;
                c.CornerRadius = s.CornerRadius;
                break;
            case (SolidLayer s, SolidLayer c):
                c.Color = s.Color;
                c.Width = s.Width;
                c.Height = s.Height;
                break;
            case (CompositionLayer s, CompositionLayer c):
                c.CompositionId = s.CompositionId;
                c.Composition = s.Composition;
                break;
            case (NullLayer, NullLayer):
            case (AdjustmentLayer, AdjustmentLayer):
                break;
        }
    }

    private static AnimationCurve CloneCurve(AnimationCurve curve)
    {
        var clone = new AnimationCurve();
        foreach (var key in curve.Keys)
            clone.Add(new Keyframe(key.Time, key.Value, key.Interpolation));
        return clone;
    }

    private static Effect CloneEffect(Effect effect)
    {
        var clone = EffectRegistry.Create(effect.Type, NewId(), effect.Name)
            ?? throw new InvalidOperationException($"エフェクト '{effect.Type}' を複製できません。");
        clone.Enabled = effect.Enabled;
        foreach (var parameter in effect.Parameters)
        {
            var target = clone.Parameters.FirstOrDefault(p => p.Name == parameter.Name);
            if (target != null) target.Value = parameter.Value;
        }
        return clone;
    }

    private static Mask CloneMask(Mask mask)
    {
        var clone = new Mask
        {
            Name = mask.Name,
            Feather = mask.Feather,
            Opacity = mask.Opacity,
            Inverted = mask.Inverted,
            Enabled = mask.Enabled,
            Mode = mask.Mode,
        };
        foreach (var point in mask.Points)
            clone.Points.Add(point);
        return clone;
    }
}
