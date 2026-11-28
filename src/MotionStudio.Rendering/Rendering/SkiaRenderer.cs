namespace MotionStudio.Rendering.Rendering;

using MotionStudio.Core;
using MotionStudio.Rendering.Abstractions;

using SkiaSharp;

/// <summary>
/// SkiaSharp ベースの <see cref="IRenderer"/> 実装。
/// GPU 上のリソースを CPU へ不要にコピーせず、SKSurface/SKCanvas 上で直接描画する。
/// </summary>
public sealed class SkiaRenderer : IRenderer
{
    private readonly ILogger _logger;
    private readonly CompositionRenderer _compositionRenderer;
    private bool _disposed;

    /// <summary>コンストラクタ。</summary>
    /// <param name="logger">ロガー。</param>
    /// <param name="compositionRenderer">コンポジションレンダラ。</param>
    public SkiaRenderer(ILogger? logger = null, CompositionRenderer? compositionRenderer = null)
    {
        _logger = logger ?? new DebugLogger();
        _compositionRenderer = compositionRenderer ?? new CompositionRenderer(logger);
    }

    /// <summary>レンダーコンテキストを開始する。</summary>
    public IRenderContext BeginFrame(IRenderTarget target, Composition composition, Time time)
    {
        if (target == null) throw new ArgumentNullException(nameof(target));
        if (composition == null) throw new ArgumentNullException(nameof(composition));
        if (target.Canvas == null) throw new InvalidOperationException("ターゲットにキャンバスが設定されていません。");

        return new RenderContext(target, composition, time, _logger);
    }

    /// <summary>コンポジションをレンダーして出力画像を取得する。</summary>
    public SKImage RenderComposition(Composition composition, Time time, int? width = null, int? height = null)
    {
        return _compositionRenderer.RenderComposition(composition, time, width, height);
    }

    /// <summary>レンダー用リソースを解放する。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _compositionRenderer.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>レンダリングコンテキストの実装。</summary>
    private sealed class RenderContext : IRenderContext
    {
        private readonly IRenderTarget _target;
        private readonly Composition _composition;
        private readonly Time _time;
        private readonly ILogger _logger;
        private bool _beginCalled;
        private bool _disposed;

        public IRenderTarget Target => _target;
        public SKCanvas Canvas => _target.Canvas ?? throw new InvalidOperationException("キャンバスが使用できません。");
        public Composition Composition => _composition;
        public Time Time => _time;

        public RenderContext(IRenderTarget target, Composition composition, Time time, ILogger logger)
        {
            _target = target;
            _composition = composition;
            _time = time;
            _logger = logger;
        }

        public void BeginFrame()
        {
            if (_beginCalled) return;
            _beginCalled = true;

            var canvas = Canvas;
            canvas.Clear(CompositionRenderer.ToSKColor(_composition.BackgroundColor));
        }

        public void EndFrame()
        {
            if (!_beginCalled) return;
            // Flush は SKSurface 側で行う（Snapshot 時に自動）。
            _logger.Info($"フレーム完了: composition={_composition.Id}, time={_time.ToSeconds():F3}s");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            GC.SuppressFinalize(this);
        }
    }
}
