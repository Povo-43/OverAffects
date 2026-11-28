namespace MotionStudio.Core.Project;

using MotionStudio.Core.Media;

/// <summary>プロジェクトのルートデータ。</summary>
public sealed class Project
{
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Untitled";
    public string? FilePath { get; set; }
    public int Version { get; set; } = 1;

    public List<Composition> Compositions { get; } = new();
    public List<IMediaSource> MediaSources { get; } = new();

    public Composition? ActiveComposition { get; set; }

    public void AddComposition(Composition composition)
    {
        if (composition == null) throw new ArgumentNullException(nameof(composition));
        Compositions.Add(composition);
        if (ActiveComposition == null) ActiveComposition = composition;
    }

    public bool RemoveComposition(string id) => Compositions.RemoveAll(c => c.Id == id) > 0;

    public Composition? GetComposition(string id) => Compositions.FirstOrDefault(c => c.Id == id);

    public void AddMedia(IMediaSource media)
    {
        if (media == null) throw new ArgumentNullException(nameof(media));
        MediaSources.Add(media);
    }

    public IMediaSource? GetMedia(string id) => MediaSources.FirstOrDefault(m => m.Id == id);
}
