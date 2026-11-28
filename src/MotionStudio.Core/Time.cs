namespace MotionStudio.Core;

/// <summary>
/// 映像制作における時間を整数ティックで管理する値型。
/// 浮動小数点秒にのみ依存せず、整数ティックを一次的な表現とする。
/// 1 ティック = 1 マイクロ秒 (10^-6 秒) の分解能を持つ。
/// </summary>
public readonly record struct Time(long Ticks)
{
    public const long TicksPerSecond = 1_000_000L; // 1 秒 = 1,000,000 ティック

    public static Time Zero => new(0);

    /// <summary>秒からティックへ変換（四捨五入）。</summary>
    public static Time FromSeconds(double seconds) => new((long)Math.Round(seconds * TicksPerSecond));

    /// <summary>フレーム番号とフレームレートからティックへ変換。</summary>
    public static Time FromFrame(int frame, double frameRate)
    {
        if (frameRate <= 0) throw new ArgumentOutOfRangeException(nameof(frameRate));
        var ticksPerFrame = (double)TicksPerSecond / frameRate;
        return new((long)Math.Round(frame * ticksPerFrame));
    }

    /// <summary>ティックを秒に変換。</summary>
    public double ToSeconds() => Ticks / (double)TicksPerSecond;

    /// <summary>フレームレートに基づくフレーム番号を取得。</summary>
    public int ToFrame(double frameRate)
    {
        if (frameRate <= 0) throw new ArgumentOutOfRangeException(nameof(frameRate));
        var ticksPerFrame = (double)TicksPerSecond / frameRate;
        return (int)Math.Floor(Ticks / ticksPerFrame);
    }

    public static Time operator +(Time a, Time b) => new(a.Ticks + b.Ticks);
    public static Time operator -(Time a, Time b) => new(a.Ticks - b.Ticks);
    public static Time operator *(Time a, double scale) => new((long)(a.Ticks * scale));
    public static Time operator /(Time a, double scale) => new(scale == 0 ? 0 : (long)(a.Ticks / scale));
    public static bool operator <(Time a, Time b) => a.Ticks < b.Ticks;
    public static bool operator >(Time a, Time b) => a.Ticks > b.Ticks;
    public static bool operator <=(Time a, Time b) => a.Ticks <= b.Ticks;
    public static bool operator >=(Time a, Time b) => a.Ticks >= b.Ticks;
}

/// <summary>フレームレート。</summary>
public readonly record struct FrameRate(double Value)
{
    public static readonly FrameRate Fps24 = new(24);
    public static readonly FrameRate Fps25 = new(25);
    public static readonly FrameRate Fps30 = new(30);
    public static readonly FrameRate Fps60 = new(60);

    public double SecondsPerFrame => 1.0 / Value;
    public long TicksPerFrame => (long)Math.Round(Time.TicksPerSecond / Value);

    public FrameRate() : this(30) { }
}
