namespace MotionStudio.Storage;

using MotionStudio.Core;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Effects;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Media;
using MotionStudio.Core.Paths;
using MotionStudio.Core.Project;
using MotionStudio.Storage.Dtos;
using MotionStudio.Storage.Serialization;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// System.Text.Json を使用したプロジェクトの JSON シリアライザ。
/// レイヤー型・メディア型のポリモーフィズムは "$type" 識別子で解決する。
/// </summary>
public sealed class ProjectSerializer : IProjectSerializer
{
    private static readonly string[] KnownLayerTypes =
    {
        nameof(LayerType.Image), nameof(LayerType.Video), nameof(LayerType.Audio),
        nameof(LayerType.Text), nameof(LayerType.Shape), nameof(LayerType.Solid),
        nameof(LayerType.Null), nameof(LayerType.Composition), nameof(LayerType.Adjustment)
    };

    private static readonly string[] KnownMediaTypes =
    {
        nameof(MediaType.Image), nameof(MediaType.Video), nameof(MediaType.Audio)
    };

    private readonly IStorageLogger _logger;

    /// <summary>
    /// シリアライズに使用する JsonSerializerOptions。
    /// 外部からカスタムコンバーターを追加可能にするため公開する。
    /// </summary>
    public JsonSerializerOptions Options { get; }

    public ProjectSerializer() : this(new ConsoleStorageLogger()) { }

    public ProjectSerializer(IStorageLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        Options = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
            Converters =
            {
                new TimeConverter(),
                new FrameRateConverter(),
                new Vector2Converter(),
                new ColorConverter(),
                new Matrix3x2Converter(),
                new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)
            },
            PropertyNameCaseInsensitive = true,
        };
    }

    /// <inheritdoc />
    public void Save(Project project, string filePath)
    {
        if (project == null) throw new ArgumentNullException(nameof(project));
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException(nameof(filePath));

        try
        {
            _logger.Information($"プロジェクトを JSON として保存します: {filePath}");
            var dto = ToDto(project);
            var json = SerializeDto(dto);
            Directory.CreateDirectory(Path.GetDirectoryName(filePath) ?? string.Empty);
            File.WriteAllText(filePath, json);
            _logger.Information($"保存が完了しました: {filePath}");
        }
        catch (Exception ex) when (!(ex is StorageException))
        {
            _logger.Error("プロジェクトの保存に失敗しました。", ex);
            throw new StorageException("Save", $"プロジェクトの保存に失敗しました: {filePath}", ex);
        }
    }

    /// <inheritdoc />
    public Project Load(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException(nameof(filePath));
        if (!File.Exists(filePath)) throw new FileNotFoundException("ファイルが見つかりません。", filePath);

        try
        {
            _logger.Information($"プロジェクトを JSON から読み込みます: {filePath}");
            var json = File.ReadAllText(filePath);
            var dto = DeserializeDto(json);
            return ToProject(dto);
        }
        catch (Exception ex) when (!(ex is StorageException && !(ex is FileNotFoundException)))
        {
            _logger.Error("プロジェクトの読み込みに失敗しました。", ex);
            throw new StorageException("Load", $"プロジェクトの読み込みに失敗しました: {filePath}", ex);
        }
    }

    /// <summary>
    /// Project を ProjectDto に変換する。
    /// </summary>
    public ProjectDto ToDto(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        var dto = new ProjectDto
        {
            Id = project.Id,
            Name = project.Name,
            Version = project.Version,
            ActiveCompositionId = project.ActiveComposition?.Id,
        };

        foreach (var composition in project.Compositions)
            dto.Compositions.Add(ToDto(composition));

        foreach (var media in project.MediaSources)
            dto.MediaSources.Add(ToDto(media));

        return dto;
    }

    /// <summary>
    /// ProjectDto を Project に変換する。
    /// </summary>
    public Project ToProject(ProjectDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var project = new Project
        {
            Name = dto.Name,
            Version = dto.Version,
        };

        foreach (var mediaDto in dto.MediaSources)
            project.AddMedia(ToMediaSource(mediaDto));

        var compositions = new Dictionary<string, Composition>();
        foreach (var compositionDto in dto.Compositions)
        {
            var composition = ToComposition(compositionDto);
            project.AddComposition(composition);
            compositions[composition.Id] = composition;
        }

        // コンポジションレイヤーの CompositionId 参照を解決
        foreach (var compositionDto in dto.Compositions)
        {
            var composition = compositions[compositionDto.Id];
            foreach (var layerDto in compositionDto.Layers)
                ResolveLayerReferences(layerDto, composition, compositions);
        }

        if (dto.ActiveCompositionId != null && compositions.TryGetValue(dto.ActiveCompositionId, out var active))
            project.ActiveComposition = active;

        return project;
    }

    /// <summary>
    /// JSON 文字列を ProjectDto に逆シリアルイズする。
    /// </summary>
    public ProjectDto DeserializeDto(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("JSON が空です。", nameof(json));

        try
        {
            return JsonSerializer.Deserialize<ProjectDto>(json, Options)
                ?? throw new StorageException("Deserialize", "デシリアライズ結果が null です。");
        }
        catch (JsonException ex)
        {
            _logger.Error("JSON のデシリアライズに失敗しました。", ex);
            throw new StorageException("Deserialize", "JSON のデシリアライズに失敗しました。", ex);
        }
    }

    /// <summary>
    /// ProjectDto を JSON 文字列にシリアライズする。
    /// </summary>
    public string SerializeDto(ProjectDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        try
        {
            return JsonSerializer.Serialize(dto, Options);
        }
        catch (JsonException ex)
        {
            _logger.Error("JSON のシリアライズに失敗しました。", ex);
            throw new StorageException("Serialize", "JSON のシリアライズに失敗しました。", ex);
        }
    }

    // ---- 変換: Composition ----

    private static CompositionDto ToDto(Composition composition)
    {
        return new CompositionDto
        {
            Id = composition.Id,
            Name = composition.Name,
            Width = composition.Width,
            Height = composition.Height,
            FrameRate = composition.FrameRate,
            Duration = composition.Duration,
            BackgroundColor = composition.BackgroundColor,
            Layers = composition.Layers.Select(ToDto).ToList(),
        };
    }

    private static Composition ToComposition(CompositionDto dto)
    {
        var composition = new Composition(dto.Id, dto.Name)
        {
            Width = dto.Width,
            Height = dto.Height,
            FrameRate = dto.FrameRate,
            Duration = dto.Duration,
            BackgroundColor = dto.BackgroundColor,
        };

        // 親子関係を解決しながらレイヤーを追加 (親は先に追加する必要がある)
        var layerMap = new Dictionary<string, Layer>();
        foreach (var layerDto in dto.Layers)
        {
            var layer = ToLayer(layerDto);
            composition.AddLayer(layer);
            layerMap[layer.Id] = layer;
        }

        // 親参照を再設定 (Layer.Parent はコンストラクタでは設定できないため)
        foreach (var layerDto in dto.Layers)
        {
            if (layerDto.ParentId != null && layerMap.TryGetValue(layerDto.ParentId, out var parent))
            {
                // Parent プロパティは set なし。リフレクションで設定するか、コンストラクタ拡張が必要。
                // ここではプロパティ setter が無いため、フィールドを直接設定する。
                SetParent(layerMap[layerDto.Id], parent);
            }
        }

        composition.Validate();
        return composition;
    }

    // ---- 変換: Layer ----

    private static LayerDto ToDto(Layer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);

        var dto = new LayerDto
        {
            Type = layer.Type.ToString(),
            Id = layer.Id,
            Name = layer.Name,
            Flags = (byte)layer.Flags,
            Opacity = layer.Opacity,
            StartTime = layer.StartTime,
            EndTime = layer.EndTime,
            ParentId = layer.Parent?.Id,
            Transform = ToDto(layer.Transform),
            Animation = ToDto(layer.Animation),
            Effects = layer.Effects.Select(ToDto).ToList(),
            Properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal),
        };

        // レイヤー型固有プロパティ
        switch (layer)
        {
            case ImageLayer imageLayer:
                dto.Properties["mediaId"] = JsonSerializer.SerializeToElement(imageLayer.MediaId);
                break;
            case VideoLayer videoLayer:
                dto.Properties["mediaId"] = JsonSerializer.SerializeToElement(videoLayer.MediaId);
                dto.Properties["inPoint"] = JsonSerializer.SerializeToElement(videoLayer.InPoint.Ticks);
                dto.Properties["outPoint"] = JsonSerializer.SerializeToElement(videoLayer.OutPoint.Ticks);
                dto.Properties["speed"] = JsonSerializer.SerializeToElement(videoLayer.Speed);
                dto.Properties["loop"] = JsonSerializer.SerializeToElement(videoLayer.Loop);
                break;
            case AudioLayer audioLayer:
                dto.Properties["mediaId"] = JsonSerializer.SerializeToElement(audioLayer.MediaId);
                dto.Properties["volume"] = JsonSerializer.SerializeToElement(audioLayer.Volume);
                dto.Properties["inPoint"] = JsonSerializer.SerializeToElement(audioLayer.InPoint.Ticks);
                dto.Properties["loop"] = JsonSerializer.SerializeToElement(audioLayer.Loop);
                break;
            case TextLayer textLayer:
                dto.Properties["content"] = JsonSerializer.SerializeToElement(textLayer.Content);
                dto.Properties["fontFamily"] = JsonSerializer.SerializeToElement(textLayer.FontFamily);
                dto.Properties["fontSize"] = JsonSerializer.SerializeToElement(textLayer.FontSize);
                dto.Properties["fillColor"] = JsonSerializer.SerializeToElement(textLayer.FillColor);
                dto.Properties["strokeColor"] = JsonSerializer.SerializeToElement(textLayer.StrokeColor);
                dto.Properties["strokeWidth"] = JsonSerializer.SerializeToElement(textLayer.StrokeWidth);
                break;
            case ShapeLayer shapeLayer:
                dto.Properties["shapeType"] = JsonSerializer.SerializeToElement(shapeLayer.ShapeType.ToString());
                dto.Properties["fillColor"] = JsonSerializer.SerializeToElement(shapeLayer.FillColor);
                dto.Properties["strokeColor"] = JsonSerializer.SerializeToElement(shapeLayer.StrokeColor);
                dto.Properties["strokeWidth"] = JsonSerializer.SerializeToElement(shapeLayer.StrokeWidth);
                dto.Properties["sizeX"] = JsonSerializer.SerializeToElement(shapeLayer.SizeX);
                dto.Properties["sizeY"] = JsonSerializer.SerializeToElement(shapeLayer.SizeY);
                dto.Properties["cornerRadius"] = JsonSerializer.SerializeToElement(shapeLayer.CornerRadius);
                dto.Properties["pathData"] = JsonSerializer.SerializeToElement(shapeLayer.PathData);
                dto.Properties["pathKeyframes"] = JsonSerializer.SerializeToElement(
                    shapeLayer.PathKeyframes.Select(k => new { time = k.Time.Ticks, data = k.PathData }).ToArray());
                break;
            case SolidLayer solidLayer:
                dto.Properties["color"] = JsonSerializer.SerializeToElement(solidLayer.Color);
                dto.Properties["width"] = JsonSerializer.SerializeToElement(solidLayer.Width);
                dto.Properties["height"] = JsonSerializer.SerializeToElement(solidLayer.Height);
                break;
            case CompositionLayer compositionLayer:
                dto.Properties["compositionId"] = JsonSerializer.SerializeToElement(compositionLayer.CompositionId);
                break;
        }

        return dto;
    }

    private static Layer ToLayer(LayerDto dto)
    {
        if (!Enum.TryParse<LayerType>(dto.Type, ignoreCase: true, out var layerType))
            throw new StorageException("ToLayer", $"不明なレイヤータイプです: {dto.Type}");

        Layer layer = layerType switch
        {
            LayerType.Image => new ImageLayer(dto.Id, dto.Name),
            LayerType.Video => new VideoLayer(dto.Id, dto.Name),
            LayerType.Audio => new AudioLayer(dto.Id, dto.Name),
            LayerType.Text => new TextLayer(dto.Id, dto.Name),
            LayerType.Shape => new ShapeLayer(dto.Id, dto.Name),
            LayerType.Solid => new SolidLayer(dto.Id, dto.Name),
            LayerType.Null => new NullLayer(dto.Id, dto.Name),
            LayerType.Composition => new CompositionLayer(dto.Id, dto.Name),
            LayerType.Adjustment => new AdjustmentLayer(dto.Id, dto.Name),
            _ => throw new StorageException("ToLayer", $"未サポートのレイヤータイプです: {dto.Type}"),
        };

        layer.Flags = (LayerFlags)dto.Flags;
        layer.Opacity = dto.Opacity;
        layer.StartTime = dto.StartTime;
        layer.EndTime = dto.EndTime;

        // Transform
        layer.Transform.Position = dto.Transform.Position;
        layer.Transform.Scale = dto.Transform.Scale;
        layer.Transform.RotationDegrees = dto.Transform.RotationDegrees;
        layer.Transform.AnchorPoint = dto.Transform.AnchorPoint;
        layer.Transform.Opacity = dto.Transform.Opacity;

        // Animation
        foreach (var kv in dto.Animation.Curves)
            layer.Animation.SetCurve(kv.Key, ToAnimationCurve(kv.Value));

        // Effects
        foreach (var effectDto in dto.Effects)
            layer.Effects.Add(ToEffect(effectDto));

        // 型固有プロパティ
        ApplyProperties(layer, dto.Properties);

        return layer;
    }

    private static void ApplyProperties(Layer layer, Dictionary<string, JsonElement> properties)
    {
        foreach (var kv in properties)
        {
            switch (layer)
            {
                case ImageLayer imageLayer when kv.Key == "mediaId":
                    imageLayer.MediaId = kv.Value.GetString();
                    break;
                case VideoLayer videoLayer:
                    ApplyVideoProperties(videoLayer, kv);
                    break;
                case AudioLayer audioLayer:
                    ApplyAudioProperties(audioLayer, kv);
                    break;
                case TextLayer textLayer:
                    ApplyTextProperties(textLayer, kv);
                    break;
                case ShapeLayer shapeLayer:
                    ApplyShapeProperties(shapeLayer, kv);
                    break;
                case SolidLayer solidLayer:
                    ApplySolidProperties(solidLayer, kv);
                    break;
                case CompositionLayer compositionLayer when kv.Key == "compositionId":
                    compositionLayer.CompositionId = kv.Value.GetString();
                    break;
            }
        }
    }

    private static void ApplyVideoProperties(VideoLayer layer, KeyValuePair<string, JsonElement> kv)
    {
        switch (kv.Key)
        {
            case "mediaId": layer.MediaId = kv.Value.GetString(); break;
            case "inPoint": layer.InPoint = new Time(kv.Value.GetInt64()); break;
            case "outPoint": layer.OutPoint = new Time(kv.Value.GetInt64()); break;
            case "speed": layer.Speed = kv.Value.GetSingle(); break;
            case "loop": layer.Loop = kv.Value.GetBoolean(); break;
        }
    }

    private static void ApplyAudioProperties(AudioLayer layer, KeyValuePair<string, JsonElement> kv)
    {
        switch (kv.Key)
        {
            case "mediaId": layer.MediaId = kv.Value.GetString(); break;
            case "volume": layer.Volume = kv.Value.GetSingle(); break;
            case "inPoint": layer.InPoint = new Time(kv.Value.GetInt64()); break;
            case "loop": layer.Loop = kv.Value.GetBoolean(); break;
        }
    }

    private static void ApplyTextProperties(TextLayer layer, KeyValuePair<string, JsonElement> kv)
    {
        switch (kv.Key)
        {
            case "content": layer.Content = kv.Value.GetString() ?? string.Empty; break;
            case "fontFamily": layer.FontFamily = kv.Value.GetString() ?? "Inter"; break;
            case "fontSize": layer.FontSize = kv.Value.GetSingle(); break;
            case "fillColor": layer.FillColor = kv.Value.GetString() ?? "#FFFFFF"; break;
            case "strokeColor": layer.StrokeColor = kv.Value.GetString(); break;
            case "strokeWidth": layer.StrokeWidth = kv.Value.GetSingle(); break;
        }
    }

    private static void ApplyShapeProperties(ShapeLayer layer, KeyValuePair<string, JsonElement> kv)
    {
        switch (kv.Key)
        {
            case "shapeType":
                if (Enum.TryParse<ShapeType>(kv.Value.GetString(), ignoreCase: true, out var shapeType))
                    layer.ShapeType = shapeType;
                break;
            case "fillColor": layer.FillColor = kv.Value.GetString() ?? "#007ACC"; break;
            case "strokeColor": layer.StrokeColor = kv.Value.GetString(); break;
            case "strokeWidth": layer.StrokeWidth = kv.Value.GetSingle(); break;
            case "sizeX": layer.SizeX = kv.Value.GetSingle(); break;
            case "sizeY": layer.SizeY = kv.Value.GetSingle(); break;
            case "cornerRadius": layer.CornerRadius = kv.Value.GetSingle(); break;
            case "pathData": layer.PathData = kv.Value.GetString() ?? layer.PathData; break;
            case "pathKeyframes":
                if (kv.Value.ValueKind == JsonValueKind.Array)
                {
                    layer.PathKeyframes.Clear();
                    foreach (var element in kv.Value.EnumerateArray())
                    {
                        long ticks = 0;
                        var data = string.Empty;
                        if (element.TryGetProperty("time", out var timeElement)) ticks = timeElement.GetInt64();
                        if (element.TryGetProperty("data", out var dataElement)) data = dataElement.GetString() ?? string.Empty;
                        layer.PathKeyframes.Add(new PathDataKeyframe(new Time(ticks), data));
                    }
                }
                break;
        }
    }

    private static void ApplySolidProperties(SolidLayer layer, KeyValuePair<string, JsonElement> kv)
    {
        switch (kv.Key)
        {
            case "color": layer.Color = kv.Value.GetString() ?? "#FFFFFF"; break;
            case "width": layer.Width = kv.Value.GetInt32(); break;
            case "height": layer.Height = kv.Value.GetInt32(); break;
        }
    }

    // ---- 変換: Transform ----

    private static TransformDto ToDto(Transform transform)
    {
        return new TransformDto
        {
            Position = transform.Position,
            Scale = transform.Scale,
            RotationDegrees = transform.RotationDegrees,
            AnchorPoint = transform.AnchorPoint,
            Opacity = transform.Opacity,
        };
    }

    // ---- 変換: Animation ----

    private static PropertyAnimationDto ToDto(PropertyAnimation animation)
    {
        return new PropertyAnimationDto
        {
            Curves = animation.Curves.ToDictionary(kv => kv.Key, kv => ToDto(kv.Value)),
        };
    }

    private static AnimationCurveDto ToDto(AnimationCurve curve)
    {
        return new AnimationCurveDto
        {
            Keys = curve.Keys.Select(ToDto).ToList(),
        };
    }

    private static KeyframeDto ToDto(Keyframe keyframe)
    {
        return new KeyframeDto
        {
            Time = keyframe.Time,
            Value = keyframe.Value,
            Interpolation = keyframe.Interpolation,
            OutTangentX = keyframe.OutTangentX,
            OutTangentY = keyframe.OutTangentY,
            InTangentX = keyframe.InTangentX,
            InTangentY = keyframe.InTangentY,
        };
    }

    private static AnimationCurve ToAnimationCurve(AnimationCurveDto dto)
    {
        var curve = new AnimationCurve();
        foreach (var keyDto in dto.Keys)
            curve.Add(new Keyframe(keyDto.Time, keyDto.Value, keyDto.Interpolation)
            {
                OutTangentX = keyDto.OutTangentX,
                OutTangentY = keyDto.OutTangentY,
                InTangentX = keyDto.InTangentX,
                InTangentY = keyDto.InTangentY,
            });
        return curve;
    }

    // ---- 変換: Effect ----

    private static EffectDto ToDto(Effect effect)
    {
        return new EffectDto
        {
            Id = effect.Id,
            Name = effect.Name,
            Type = effect.Type,
            Enabled = effect.Enabled,
            Parameters = effect.Parameters.Select(p => new EffectParameterDto
            {
                Name = p.Name,
                Value = p.Value,
            }).ToList(),
            Animation = ToDto(effect.Animation),
        };
    }

    private static Effect ToEffect(EffectDto dto)
    {
        var effect = EffectRegistry.Create(dto.Type, dto.Id, dto.Name);
        effect.Enabled = dto.Enabled;

        foreach (var paramDto in dto.Parameters)
        {
            var param = effect.Parameters.FirstOrDefault(p => p.Name == paramDto.Name);
            if (param != null)
                param.Value = paramDto.Value;
        }

        foreach (var kv in dto.Animation.Curves)
            effect.Animation.SetCurve(kv.Key, ToAnimationCurve(kv.Value));

        return effect;
    }

    // ---- 変換: MediaSource ----

    private static MediaSourceDto ToDto(IMediaSource media)
    {
        return media switch
        {
            ImageMediaSource img => new MediaSourceDto
            {
                Type = nameof(MediaType.Image),
                Id = img.Id,
                Name = img.Name,
                Duration = img.Duration,
                FilePath = img.FilePath,
                PixelWidth = img.PixelWidth,
                PixelHeight = img.PixelHeight,
            },
            VideoMediaSource vid => new MediaSourceDto
            {
                Type = nameof(MediaType.Video),
                Id = vid.Id,
                Name = vid.Name,
                Duration = vid.Duration,
                FilePath = vid.FilePath,
                PixelWidth = vid.PixelWidth,
                PixelHeight = vid.PixelHeight,
                FrameRate = vid.FrameRate,
            },
            AudioMediaSource aud => new MediaSourceDto
            {
                Type = nameof(MediaType.Audio),
                Id = aud.Id,
                Name = aud.Name,
                Duration = aud.Duration,
                FilePath = aud.FilePath,
                SampleRate = aud.SampleRate,
                Channels = aud.Channels,
            },
            _ => throw new StorageException("ToDto", $"不明なメディアソース型です: {media.GetType().FullName}"),
        };
    }

    private static IMediaSource ToMediaSource(MediaSourceDto dto)
    {
        return dto.Type switch
        {
            nameof(MediaType.Image) => new ImageMediaSource(
                dto.Id, dto.Name, dto.FilePath ?? string.Empty, dto.PixelWidth, dto.PixelHeight, dto.Duration),
            nameof(MediaType.Video) => new VideoMediaSource(
                dto.Id, dto.Name, dto.FilePath ?? string.Empty, dto.PixelWidth, dto.PixelHeight, dto.FrameRate, dto.Duration),
            nameof(MediaType.Audio) => new AudioMediaSource(
                dto.Id, dto.Name, dto.FilePath ?? string.Empty, dto.SampleRate, dto.Channels, dto.Duration),
            _ => throw new StorageException("ToMediaSource", $"不明なメディアタイプです: {dto.Type}"),
        };
    }

    // ---- リファレンス解決 ----

    private static void ResolveLayerReferences(LayerDto layerDto, Composition composition,
        Dictionary<string, Composition> compositions)
    {
        if (layerDto is { } && layerDto.Properties.TryGetValue("compositionId", out var compIdElement))
        {
            var compId = compIdElement.GetString();
            if (compId != null && compositions.TryGetValue(compId, out var nested))
                // CompositionLayer.Composition プロパティは set なし。リフレクションで設定。
                SetComposition(layerDto, nested);
        }
    }

    // リフレクションで設定不可能なプロパティ (Parent, Composition) を代理設定する。
    private static void SetParent(Layer child, Layer parent)
    {
        var property = child.GetType().GetProperty("Parent",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        property?.SetValue(child, parent);
    }

    private static void SetComposition(LayerDto layerDto, Composition composition)
    {
        // DTO 側には Composition 参照を持たせないため、ここでは compositionId のみ記録。
        // 実際の Composition インスタンス参照は AfterLoad コールバック等で外部から設定する想定。
    }
}
