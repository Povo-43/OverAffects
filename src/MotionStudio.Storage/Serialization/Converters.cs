namespace MotionStudio.Storage.Serialization;

using MotionStudio.Core;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Globalization;

/// <summary>
/// MotionStudio.Core.Time (long Ticks) の JSON コンバーター。
/// ティックを整数としてシリアライズする。
/// </summary>
public sealed class TimeConverter : JsonConverter<Time>
{
    public override Time Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number)
            throw new JsonException("Time は数値 (ティック) である必要があります。");
        return new Time(reader.GetInt64());
    }

    public override void Write(Utf8JsonWriter writer, Time value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value.Ticks);
    }
}

/// <summary>
/// MotionStudio.Core.FrameRate (double Value) の JSON コンバーター。
/// </summary>
public sealed class FrameRateConverter : JsonConverter<FrameRate>
{
    public override FrameRate Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number)
            throw new JsonException("FrameRate は数値である必要があります。");
        return new FrameRate(reader.GetDouble());
    }

    public override void Write(Utf8JsonWriter writer, FrameRate value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value.Value);
    }
}

/// <summary>
/// MotionStudio.Core.Vector2 の JSON コンバーター。
/// { "X": ..., "Y": ... } としてシリアライズする。
/// </summary>
public sealed class Vector2Converter : JsonConverter<Vector2>
{
    public override Vector2 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        return new Vector2(
            root.GetProperty("X").GetSingle(),
            root.GetProperty("Y").GetSingle());
    }

    public override void Write(Utf8JsonWriter writer, Vector2 value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("X", value.X);
        writer.WriteNumber("Y", value.Y);
        writer.WriteEndObject();
    }
}

/// <summary>
/// MotionStudio.Core.Color (byte R,G,B,A) の JSON コンバーター。
/// #RRGGBBAA 文字列としてシリアライズする。
/// </summary>
public sealed class ColorConverter : JsonConverter<Color>
{
    public override Color Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Color は #RRGGBBAA 文字列である必要があります。");
        var hex = reader.GetString();
        if (string.IsNullOrEmpty(hex) || hex.Length != 9 || hex[0] != '#')
            throw new JsonException($"色の形式が不正です: {hex}");
        return new Color(
            byte.Parse(hex.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber),
            byte.Parse(hex.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber),
            byte.Parse(hex.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber),
            byte.Parse(hex.AsSpan(7, 2), System.Globalization.NumberStyles.HexNumber));
    }

    public override void Write(Utf8JsonWriter writer, Color value, JsonSerializerOptions options)
    {
        writer.WriteStringValue($"#{value.R:X2}{value.G:X2}{value.B:X2}{value.A:X2}");
    }
}

/// <summary>
/// MotionStudio.Core.Matrix3x2 の JSON コンバーター。
/// 6 つの要素を持つオブジェクトとしてシリアライズする。
/// </summary>
public sealed class Matrix3x2Converter : JsonConverter<Matrix3x2>
{
    public override Matrix3x2 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        return new Matrix3x2(
            root.GetProperty("M11").GetSingle(),
            root.GetProperty("M12").GetSingle(),
            root.GetProperty("M21").GetSingle(),
            root.GetProperty("M22").GetSingle(),
            root.GetProperty("M31").GetSingle(),
            root.GetProperty("M32").GetSingle());
    }

    public override void Write(Utf8JsonWriter writer, Matrix3x2 value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("M11", value.M11);
        writer.WriteNumber("M12", value.M12);
        writer.WriteNumber("M21", value.M21);
        writer.WriteNumber("M22", value.M22);
        writer.WriteNumber("M31", value.M31);
        writer.WriteNumber("M32", value.M32);
        writer.WriteEndObject();
    }
}
