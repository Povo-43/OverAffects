namespace MotionStudio.Core.Paths;

using MotionStudio.Core;

/// <summary>三次ベジェ 1 区分 (始点は前区分の終点)。</summary>
public readonly record struct CubicSegment(Vector2 Control1, Vector2 Control2, Vector2 End);

/// <summary>SVG パスデータを解析した結果。区分列に平坦化されている。</summary>
public sealed class ParsedPathGeometry
{
    /// <summary>パスの開始点 (Z で閉じる先)。</summary>
    public Vector2 StartPoint { get; internal set; }

    /// <summary>三次ベジェ区分列。</summary>
    public List<CubicSegment> Segments { get; } = new();

    /// <summary>閉じたパス (Z 終端) か。</summary>
    public bool IsClosed { get; internal set; }
}

/// <summary>
/// SVG パスデータ (d 属性) のパーサ。M/L/H/V/C/S/Q/T/A/Z (大文字小文字 = 絶対/相対) に対応し、
/// 内部ですべて三次ベジェ区分へ平坦化する。円弧 (A) は SVG 仕様に沿って円弧→ベジェ近似する。
/// </summary>
public static class SvgPathParser
{
    /// <summary>パスデータを解析する。解析に失敗した場合は例外を投げる。</summary>
    public static ParsedPathGeometry Parse(string pathData)
    {
        if (string.IsNullOrWhiteSpace(pathData)) throw new ArgumentException("パスデータが空です。", nameof(pathData));

        var geometry = new ParsedPathGeometry();
        var tokenizer = new Tokenizer(pathData);
        var current = Vector2.Zero;
        var startPoint = Vector2.Zero;
        var lastCubicControl = (Vector2?)null;
        var lastQuadControl = (Vector2?)null;
        var lastCommand = '\0';

        while (!tokenizer.End)
        {
            var command = tokenizer.ReadCommand(lastCommand);
            var relative = char.IsLower(command);
            var normalized = char.ToUpperInvariant(command);

            switch (normalized)
            {
                case 'M':
                {
                    var first = true;
                    while (tokenizer.TryReadCoordinate(relative, current, out var point))
                    {
                        if (first)
                        {
                            current = point;
                            startPoint = point;
                            geometry.StartPoint = point;
                            first = false;
                        }
                        else
                        {
                            // M の後続座標は暗黙の L として扱う。
                            geometry.Segments.Add(new CubicSegment(current, point, point));
                            current = point;
                        }
                    }
                    lastCubicControl = null;
                    lastQuadControl = null;
                    break;
                }
                case 'L':
                {
                    while (tokenizer.TryReadCoordinate(relative, current, out var point))
                    {
                        geometry.Segments.Add(new CubicSegment(current, point, point));
                        current = point;
                    }
                    lastCubicControl = null;
                    lastQuadControl = null;
                    break;
                }
                case 'H':
                {
                    while (tokenizer.TryReadNumber(out var x))
                    {
                        var point = new Vector2(relative ? current.X + x : x, current.Y);
                        geometry.Segments.Add(new CubicSegment(current, point, point));
                        current = point;
                    }
                    lastCubicControl = null;
                    lastQuadControl = null;
                    break;
                }
                case 'V':
                {
                    while (tokenizer.TryReadNumber(out var y))
                    {
                        var point = new Vector2(current.X, relative ? current.Y + y : y);
                        geometry.Segments.Add(new CubicSegment(current, point, point));
                        current = point;
                    }
                    lastCubicControl = null;
                    lastQuadControl = null;
                    break;
                }
                case 'C':
                {
                    while (tokenizer.TryReadCoordinate(relative, current, out var c1))
                    {
                        if (!tokenizer.TryReadCoordinate(relative, current, out var c2) ||
                            !tokenizer.TryReadCoordinate(relative, current, out var end))
                        {
                            throw new FormatException("C コマンドの座標が不足しています。");
                        }
                        geometry.Segments.Add(new CubicSegment(c1, c2, end));
                        lastCubicControl = c2;
                        current = end;
                    }
                    lastQuadControl = null;
                    break;
                }
                case 'S':
                {
                    while (tokenizer.TryReadCoordinate(relative, current, out var c2))
                    {
                        if (!tokenizer.TryReadCoordinate(relative, current, out var end))
                        {
                            throw new FormatException("S コマンドの座標が不足しています。");
                        }
                        // 前の C/S の第 2 制御点を現在点で反射させる。
                        var c1 = lastCubicControl is { } prev
                            ? current + (current - prev)
                            : current;
                        geometry.Segments.Add(new CubicSegment(c1, c2, end));
                        lastCubicControl = c2;
                        current = end;
                    }
                    lastQuadControl = null;
                    break;
                }
                case 'Q':
                {
                    while (tokenizer.TryReadCoordinate(relative, current, out var control))
                    {
                        if (!tokenizer.TryReadCoordinate(relative, current, out var end))
                        {
                            throw new FormatException("Q コマンドの座標が不足しています。");
                        }
                        AddQuadSegment(geometry, current, control, end);
                        lastQuadControl = control;
                        current = end;
                    }
                    lastCubicControl = null;
                    break;
                }
                case 'T':
                {
                    while (tokenizer.TryReadCoordinate(relative, current, out var end))
                    {
                        var control = lastQuadControl is { } prev
                            ? current + (current - prev)
                            : current;
                        AddQuadSegment(geometry, current, control, end);
                        lastQuadControl = control;
                        current = end;
                    }
                    lastCubicControl = null;
                    break;
                }
                case 'A':
                {
                    while (tokenizer.TryReadNumber(out var rx) &&
                           tokenizer.TryReadNumber(out var ry) &&
                           tokenizer.TryReadNumber(out var rotation) &&
                           tokenizer.TryReadFlag(out var largeArc) &&
                           tokenizer.TryReadFlag(out var sweep) &&
                           tokenizer.TryReadCoordinate(relative, current, out var end))
                    {
                        foreach (var segment in ConvertArc(current, rx, ry, rotation, largeArc, sweep, end))
                        {
                            geometry.Segments.Add(segment);
                        }
                        current = end;
                    }
                    lastCubicControl = null;
                    lastQuadControl = null;
                    break;
                }
                case 'Z':
                {
                    geometry.IsClosed = true;
                    geometry.Segments.Add(new CubicSegment(current, startPoint, startPoint));
                    current = startPoint;
                    lastCubicControl = null;
                    lastQuadControl = null;
                    break;
                }
                default:
                    throw new FormatException($"未対応のパスコマンド '{command}' です。");
            }

            lastCommand = command;
        }

        return geometry;
    }

    private static void AddQuadSegment(ParsedPathGeometry geometry, Vector2 current, Vector2 control, Vector2 end)
    {
        // 二次ベジェ → 三次ベジェ変換: C1 = P0 + 2/3 (Q - P0), C2 = P3 + 2/3 (Q - P3)
        var c1 = current + (control - current) * (2f / 3f);
        var c2 = end + (control - end) * (2f / 3f);
        geometry.Segments.Add(new CubicSegment(c1, c2, end));
    }

    /// <summary>円弧 (A) を 90 度以内の三次ベジェ区分へ変換する (SVG 仕様 Appendix の近似)。</summary>
    private static IEnumerable<CubicSegment> ConvertArc(
        Vector2 from, float rx, float ry, float rotationDegrees, bool largeArc, bool sweep, Vector2 to)
    {
        // 半径が 0 の場合は直線扱い。
        if (rx == 0 || ry == 0 || (from.X == to.X && from.Y == to.Y))
        {
            yield return new CubicSegment(from, to, to);
            yield break;
        }

        var phi = System.MathF.PI / 180f * rotationDegrees;
        var cosPhi = System.MathF.Cos(phi);
        var sinPhi = System.MathF.Sin(phi);

        rx = System.MathF.Abs(rx);
        ry = System.MathF.Abs(ry);

        var dx2 = (from.X - to.X) / 2f;
        var dy2 = (from.Y - to.Y) / 2f;
        var x1p = cosPhi * dx2 + sinPhi * dy2;
        var y1p = -sinPhi * dx2 + cosPhi * dy2;

        // 半径が小さすぎる場合は拡大する。
        var lambda = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry);
        if (lambda > 1f)
        {
            var sqrtLambda = System.MathF.Sqrt(lambda);
            rx *= sqrtLambda;
            ry *= sqrtLambda;
        }

        var rx2 = rx * rx;
        var ry2 = ry * ry;
        var numerator = rx2 * ry2 - rx2 * y1p * y1p - ry2 * x1p * x1p;
        var denominator = rx2 * y1p * y1p + ry2 * x1p * x1p;
        var factor = System.MathF.Sqrt(System.MathF.Max(0f, numerator / denominator));
        if (largeArc == sweep)
        {
            factor = -factor;
        }

        var cxp = factor * rx * y1p / ry;
        var cyp = -factor * ry * x1p / rx;
        var cx = cosPhi * cxp - sinPhi * cyp + (from.X + to.X) / 2f;
        var cy = sinPhi * cxp + cosPhi * cyp + (from.Y + to.Y) / 2f;

        static float Angle(Vector2 ux, Vector2 uy)
        {
            var dot = ux.X * uy.X + ux.Y * uy.Y;
            var length = System.MathF.Sqrt(ux.X * ux.X + ux.Y * ux.Y) * System.MathF.Sqrt(uy.X * uy.X + uy.Y * uy.Y);
            var angle = System.MathF.Acos(System.Math.Clamp(dot / (length == 0 ? 1f : length), -1f, 1f));
            if (ux.X * uy.Y - ux.Y * uy.X < 0)
            {
                angle = -angle;
            }
            return angle;
        }

        var theta1 = Angle(new Vector2(1, 0), new Vector2((x1p - cxp) / rx, (y1p - cyp) / ry));
        var deltaTheta = Angle(
            new Vector2((x1p - cxp) / rx, (y1p - cyp) / ry),
            new Vector2((-x1p - cxp) / rx, (-y1p - cyp) / ry));

        if (!sweep && deltaTheta > 0)
        {
            deltaTheta -= 2f * System.MathF.PI;
        }
        else if (sweep && deltaTheta < 0)
        {
            deltaTheta += 2f * System.MathF.PI;
        }

        // 90 度以下ずつに分割してベジェ近似する。
        var segmentCount = System.Math.Max(1, (int)System.MathF.Ceiling(System.MathF.Abs(deltaTheta) / (System.MathF.PI / 2f)));
        var delta = deltaTheta / segmentCount;
        var t = 4f / 3f * System.MathF.Tan(delta / 4f);

        var theta = theta1;
        for (var i = 0; i < segmentCount; i++)
        {
            var cosTheta1 = System.MathF.Cos(theta);
            var sinTheta1 = System.MathF.Sin(theta);
            var theta2 = theta + delta;
            var cosTheta2 = System.MathF.Cos(theta2);
            var sinTheta2 = System.MathF.Sin(theta2);

            var startPointLocal = new Vector2(rx * cosTheta1, ry * sinTheta1);
            var endPointLocal = new Vector2(rx * cosTheta2, ry * sinTheta2);

            var p1 = new Vector2(
                cx + cosPhi * startPointLocal.X - sinPhi * startPointLocal.Y,
                cy + sinPhi * startPointLocal.X + cosPhi * startPointLocal.Y);
            var p2 = new Vector2(
                cx + cosPhi * endPointLocal.X - sinPhi * endPointLocal.Y,
                cy + sinPhi * endPointLocal.X + cosPhi * endPointLocal.Y);

            var d1 = new Vector2(-rx * sinTheta1, ry * cosTheta1);
            var d2 = new Vector2(-rx * sinTheta2, ry * cosTheta2);
            var c1 = p1 + new Vector2(
                cosPhi * d1.X - sinPhi * d1.Y, sinPhi * d1.X + cosPhi * d1.Y) * t;
            var c2 = p2 - new Vector2(
                cosPhi * d2.X - sinPhi * d2.Y, sinPhi * d2.X + cosPhi * d2.Y) * t;

            if (i == segmentCount - 1)
            {
                p2 = to; // 誤差を吸収して正確な終点に一致させる。
            }

            yield return new CubicSegment(c1, c2, p2);
            theta = theta2;
        }
    }

    /// <summary>パスデータのトークナイザ。数値とコマンド文字を切り出す。</summary>
    private sealed class Tokenizer
    {
        private readonly string _text;
        private int _index;

        public Tokenizer(string text)
        {
            _text = text;
        }

        public bool End => _index >= _text.Length;

        /// <summary>次のコマンド文字を読む。同一コマンドの反復座標 (省略記法) も扱う。</summary>
        public char ReadCommand(char previousCommand)
        {
            SkipSeparators();
            if (_index >= _text.Length) throw new FormatException("パスデータが予期せず終了しました。");

            var ch = _text[_index];
            if (char.IsLetter(ch))
            {
                _index++;
                return ch;
            }

            // コマンド省略: 直前のコマンドを反復する (M の反復は L)。
            if (previousCommand is 'M' or 'm') return previousCommand == 'M' ? 'L' : 'l';
            if (previousCommand == '\0') throw new FormatException("パスデータがコマンドで始まっていません。");
            return previousCommand;
        }

        public bool TryReadCoordinate(bool relative, Vector2 current, out Vector2 point)
        {
            if (!TryReadNumber(out var x))
            {
                point = default;
                return false;
            }
            if (!TryReadNumber(out var y))
            {
                throw new FormatException("座標の Y 成分が不足しています。");
            }

            point = relative ? new Vector2(current.X + x, current.Y + y) : new Vector2(x, y);
            SkipSeparatorsKeepCommands();
            return true;
        }

        public bool TryReadNumber(out float value)
        {
            SkipSeparators();
            var start = _index;
            if (_index < _text.Length && (_text[_index] == '+' || _text[_index] == '-')) _index++;
            var digits = false;
            var dot = false;
            var exponent = false;
            while (_index < _text.Length)
            {
                var ch = _text[_index];
                if (char.IsDigit(ch))
                {
                    digits = true;
                    _index++;
                }
                else if (ch == '.' && !dot && !exponent)
                {
                    dot = true;
                    _index++;
                }
                else if ((ch == 'e' || ch == 'E') && digits && !exponent)
                {
                    // 指数表現 (例: 1e-3)。符号が続く場合もある。
                    var lookahead = _index + 1;
                    if (lookahead < _text.Length && (_text[lookahead] == '+' || _text[lookahead] == '-')) lookahead++;
                    if (lookahead < _text.Length && char.IsDigit(_text[lookahead]))
                    {
                        exponent = true;
                        _index = lookahead;
                    }
                    else
                    {
                        break;
                    }
                }
                else
                {
                    break;
                }
            }

            if (!digits)
            {
                _index = start;
                value = 0;
                return false;
            }

            value = float.Parse(_text[start.._index], System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        public bool TryReadFlag(out bool flag)
        {
            SkipSeparators();
            if (_index >= _text.Length)
            {
                flag = false;
                return false;
            }

            var ch = _text[_index];
            if (ch is '0' or '1')
            {
                flag = ch == '1';
                _index++;
                SkipSeparatorsKeepCommands();
                return true;
            }

            throw new FormatException("円弧フラグは 0 か 1 である必要があります。");
        }

        private void SkipSeparators()
        {
            while (_index < _text.Length && (char.IsWhiteSpace(_text[_index]) || _text[_index] == ','))
            {
                _index++;
            }
        }

        private void SkipSeparatorsKeepCommands() => SkipSeparators();
    }
}
