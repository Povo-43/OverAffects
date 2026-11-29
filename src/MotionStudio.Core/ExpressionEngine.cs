namespace MotionStudio.Core;

using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// 簡易的な数式評価エンジン。
/// レイヤープロパティやエフェクトパラメータに式ベースで値を設定できる。
/// サポート: 四則演算, カッコ, 変数, 関数 (sin, cos, abs, など)。
/// </summary>
public sealed class ExpressionEngine
{
    private readonly Dictionary<string, double> _variables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Func<double[], double>> _functions = new(StringComparer.OrdinalIgnoreCase)
    {
        { "sin", args => Math.Sin(args[0]) },
        { "cos", args => Math.Cos(args[0]) },
        { "tan", args => Math.Tan(args[0]) },
        { "abs", args => Math.Abs(args[0]) },
        { "sqrt", args => Math.Sqrt(args[0]) },
        { "pow", args => Math.Pow(args[0], args[1]) },
        { "min", args => Math.Min(args[0], args[1]) },
        { "max", args => Math.Max(args[0], args[1]) },
        { "floor", args => Math.Floor(args[0]) },
        { "ceil", args => Math.Ceiling(args[0]) },
        { "round", args => Math.Round(args[0]) },
        { "time", args => args.Length > 0 ? args[0] : 0 },
    };

    /// <summary>変数を設定する。</summary>
    public void SetVariable(string name, double value) => _variables[name] = value;

    /// <summary>変数を削除する。</summary>
    public bool RemoveVariable(string name) => _variables.Remove(name);

    /// <summary>すべての変数をクリアする。</summary>
    public void ClearVariables() => _variables.Clear();

    /// <summary>関数を登録する。</summary>
    public void RegisterFunction(string name, Func<double[], double> func) => _functions[name] = func;

    /// <summary>数式を評価する。</summary>
    /// <param name="expression">数式文字列。</param>
    /// <returns>評価結果。</returns>
    /// <exception cref="ExpressionException">構文エラー・未定義変数・ゼロ除算など。</exception>
    public double Evaluate(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression)) return 0;

        var tokens = Tokenize(expression);
        var parser = new Parser(tokens, _variables, _functions);
        return parser.Parse();
    }

    /// <summary>トークナイザー。</summary>
    private static List<Token> Tokenize(string input)
    {
        var tokens = new List<Token>();
        var i = 0;

        while (i < input.Length)
        {
            var c = input[i];

            if (char.IsWhiteSpace(c)) { i++; continue; }

            // 数値。
            if (char.IsDigit(c) || c == '.')
            {
                var start = i;
                while (i < input.Length && (char.IsDigit(input[i]) || input[i] == '.')) i++;
                var numberText = input.Substring(start, i - start);
                tokens.Add(new Token(TokenType.Number, double.Parse(numberText, CultureInfo.InvariantCulture)));
                continue;
            }

            // 文字 (変数名 or 関数名)。
            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < input.Length && (char.IsLetterOrDigit(input[i]) || input[i] == '_')) i++;
                var text = input.Substring(start, i - start);
                tokens.Add(new Token(TokenType.Identifier, text));
                continue;
            }

            // 演算子・カッコ・カンマ。
            switch (c)
            {
                case '+': tokens.Add(new Token(TokenType.Plus)); break;
                case '-': tokens.Add(new Token(TokenType.Minus)); break;
                case '*': tokens.Add(new Token(TokenType.Multiply)); break;
                case '/': tokens.Add(new Token(TokenType.Divide)); break;
                case '^': tokens.Add(new Token(TokenType.Power)); break;
                case '(': tokens.Add(new Token(TokenType.LeftParen)); break;
                case ')': tokens.Add(new Token(TokenType.RightParen)); break;
                case ',': tokens.Add(new Token(TokenType.Comma)); break;
                default:
                    throw new ExpressionException($"不明な文字: '{c}'");
            }

            i++;
        }

        tokens.Add(new Token(TokenType.Eof));
        return tokens;
    }

    /// <summary>トークン。</summary>
    private readonly struct Token
    {
        public Token(TokenType type, object? value = null)
        {
            Type = type;
            Value = value;
        }

        public TokenType Type { get; }
        public object? Value { get; }
    }

    private enum TokenType
    {
        Number,
        Identifier,
        Plus,
        Minus,
        Multiply,
        Divide,
        Power,
        LeftParen,
        RightParen,
        Comma,
        Eof,
    }

    /// <summary>再帰下降パーサー。</summary>
    private sealed class Parser
    {
        private readonly List<Token> _tokens;
        private readonly Dictionary<string, double> _variables;
        private readonly Dictionary<string, Func<double[], double>> _functions;
        private int _pos;

        public Parser(List<Token> tokens, Dictionary<string, double> variables, Dictionary<string, Func<double[], double>> functions)
        {
            _tokens = tokens;
            _variables = variables;
            _functions = functions;
            _pos = 0;
        }

        public double Parse()
        {
            var result = ParseExpression();
            if (Current.Type != TokenType.Eof)
                throw new ExpressionException($"予期しないトークン: {Current.Type}");
            return result;
        }

        private Token Current => _tokens[_pos];
        private Token Advance() => _tokens[_pos++];

        private double ParseExpression()
        {
            var left = ParseTerm();

            while (Current.Type == TokenType.Plus || Current.Type == TokenType.Minus)
            {
                var op = Advance();
                var right = ParseTerm();
                left = op.Type == TokenType.Plus ? left + right : left - right;
            }

            return left;
        }

        private double ParseTerm()
        {
            var left = ParseFactor();

            while (Current.Type == TokenType.Multiply || Current.Type == TokenType.Divide)
            {
                var op = Advance();
                var right = ParseFactor();

                if (op.Type == TokenType.Multiply)
                    left *= right;
                else
                {
                    if (right == 0) throw new ExpressionException("ゼロ除算");
                    left /= right;
                }
            }

            return left;
        }

        private double ParseFactor()
        {
            var left = ParseUnary();

            while (Current.Type == TokenType.Power)
            {
                Advance();
                var right = ParseFactor();
                left = Math.Pow(left, right);
            }

            return left;
        }

        private double ParseUnary()
        {
            if (Current.Type == TokenType.Minus)
            {
                Advance();
                return -ParseUnary();
            }

            if (Current.Type == TokenType.Plus)
            {
                Advance();
                return ParseUnary();
            }

            return ParsePrimary();
        }

        private double ParsePrimary()
        {
            var token = Advance();

            if (token.Type == TokenType.Number)
                return (double)token.Value!;

            if (token.Type == TokenType.Identifier)
                return ParseIdentifier((string)token.Value!);

            if (token.Type == TokenType.LeftParen)
            {
                var result = ParseExpression();
                Expect(TokenType.RightParen);
                return result;
            }

            throw new ExpressionException($"予期しないトークン: {token.Type}");
        }

        private double ParseIdentifier(string name)
        {
            // 関数呼び出しか変数か。
            if (Current.Type == TokenType.LeftParen)
            {
                Advance(); // '('
                var args = new List<double>();
                if (Current.Type != TokenType.RightParen)
                {
                    args.Add(ParseExpression());
                    while (Current.Type == TokenType.Comma)
                    {
                        Advance();
                        args.Add(ParseExpression());
                    }
                }
                Expect(TokenType.RightParen);

                if (!_functions.TryGetValue(name, out var func))
                    throw new ExpressionException($"未定義の関数: {name}");
                return func(args.ToArray());
            }

            if (!_variables.TryGetValue(name, out var value))
                throw new ExpressionException($"未定義の変数: {name}");
            return value;
        }

        private void Expect(TokenType type)
        {
            if (Current.Type != type)
                throw new ExpressionException($"予期されたトークン: {type}, 実際: {Current.Type}");
            Advance();
        }
    }
}

/// <summary>数式評価例外。</summary>
public sealed class ExpressionException : Exception
{
    public ExpressionException(string message) : base(message) { }
}
