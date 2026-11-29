namespace MotionStudio.Core;

using System.Collections.Generic;

/// <summary>1 つのパーティクル。</summary>
public sealed class Particle
{
    public Vector2 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public Color Color { get; set; } = Color.White;
    public float Size { get; set; } = 4f;
    public float Life { get; set; } = 1f;      // 残り寿命 (秒)
    public float LifeMax { get; set; } = 1f;   // 初期寿命 (秒)
    public bool Active { get; set; } = true;

    public float NormalizedLife => LifeMax > 0 ? Life / LifeMax : 0f;
}

/// <summary>パーティクルシステム。エミッターからパーティクルを放出し、物理更新を行う。</summary>
public sealed class ParticleSystem
{
    private readonly List<Particle> _particles = new();
    private readonly Random _random = new();

    /// <summary>エミッター位置。</summary>
    public Vector2 EmitterPosition { get; set; } = Vector2.Zero;

    /// <summary>1 秒あたりの放出数。</summary>
    public float EmissionRate { get; set; } = 10f;

    /// <summary>初期速度範囲。</summary>
    public Vector2 VelocityMin { get; set; } = new(-50, -50);
    public Vector2 VelocityMax { get; set; } = new(50, 50);

    /// <summary>初期サイズ範囲。</summary>
    public float SizeMin { get; set; } = 2f;
    public float SizeMax { get; set; } = 6f;

    /// <summary>寿命範囲 (秒)。</summary>
    public float LifeMin { get; set; } = 0.5f;
    public float LifeMax { get; set; } = 2.0f;

    /// <summary>重力 (Y 方向加速度)。</summary>
    public Vector2 Gravity { get; set; } = new(0, 98f);

    /// <summary>減速係数 (0..1, 1 で減速なし)。</summary>
    public float Damping { get; set; } = 0.98f;

    /// <summary>アクティブなパーティクル一覧。</summary>
    public IReadOnlyList<Particle> Particles => _particles;

    /// <summary>指定秒数だけシステムを更新する。</summary>
    /// <param name="deltaSeconds">経過秒数。</param>
    public void Update(double deltaSeconds)
    {
        if (deltaSeconds <= 0) return;

        // 放出。
        var emitCount = (int)(EmissionRate * deltaSeconds);
        for (var i = 0; i < emitCount; i++)
            Emit();

        // 更新。
        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            if (!p.Active)
            {
                _particles.RemoveAt(i);
                continue;
            }

            p.Position = p.Position + p.Velocity * (float)deltaSeconds;
            p.Velocity = p.Velocity + Gravity * (float)deltaSeconds;
            p.Velocity = p.Velocity * Damping;
            p.Life -= (float)deltaSeconds;

            if (p.Life <= 0)
                p.Active = false;
        }
    }

    /// <summary>パーティクルを 1 つ放出する。</summary>
    public void Emit()
    {
        var p = new Particle
        {
            Position = EmitterPosition,
            Velocity = new Vector2(
                (float)(_random.NextDouble() * (VelocityMax.X - VelocityMin.X) + VelocityMin.X),
                (float)(_random.NextDouble() * (VelocityMax.Y - VelocityMin.Y) + VelocityMin.Y)),
            Size = (float)(_random.NextDouble() * (SizeMax - SizeMin) + SizeMin),
            Life = (float)(_random.NextDouble() * (LifeMax - LifeMin) + LifeMin),
            LifeMax = LifeMax,
            Color = Color.White,
        };
        _particles.Add(p);
    }

    /// <summary>すべてのパーティクルをクリアする。</summary>
    public void Clear() => _particles.Clear();
}
