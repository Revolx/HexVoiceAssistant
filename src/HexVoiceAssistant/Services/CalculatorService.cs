using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>Result of evaluating a <see cref="CalculatorCommand"/>: the answer text (also used for history) and whether a bare number was returned.</summary>
public sealed record CalculatorResult(bool Success, string Message, bool IsBare = false);

/// <summary>
/// Offline calculator for the built-in voice utility commands. A small recursive-descent parser evaluates
/// decimal arithmetic (+ - * /), unary signs, parentheses, postfix percent and "N% of M", with a depth limit
/// and a maximum expression length. No eval, no scripting host, no network. Success wording is
/// "12 × 8 = 96."; errors are "I can't divide by zero." or "I couldn't work out that calculation.".
/// </summary>
public static class CalculatorService
{
    public const int MaxExpressionLength = CalculatorCommandParser.MaxExpressionLength;
    public const int MaxDepth = 24;

    private const string InvalidMessage = "I couldn't work out that calculation.";
    private const string DivideByZeroMessage = "I can't divide by zero.";

    public static CalculatorResult Evaluate(CalculatorCommand command)
    {
        if (command is null) throw new ArgumentNullException(nameof(command));
        var expression = command.Expression ?? string.Empty;
        if (string.IsNullOrWhiteSpace(expression) || expression.Length > MaxExpressionLength)
            return Failed(divideByZero: false);
        try
        {
            var node = new ExpressionParser(expression).Parse();
            var value = EvaluateNode(node);
            var formatted = FormatNumber(value);
            if (!node.HasOperation) return new CalculatorResult(true, formatted + ".", IsBare: true);
            return new CalculatorResult(true, Render(node) + " = " + formatted + ".", IsBare: false);
        }
        catch (CalculatorException ex)
        {
            return Failed(ex.DivideByZero);
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException or FormatException)
        {
            return Failed(divideByZero: ex is DivideByZeroException);
        }
    }

    /// <summary>Formats a decimal with invariant '.' and up to 4 decimal places, trimming trailing zeros; integers have no decimal point.</summary>
    public static string FormatNumber(decimal value)
    {
        var rounded = Math.Round(value, 4, MidpointRounding.AwayFromZero);
        if (rounded == 0m) return "0";
        return rounded.ToString("0.####", CultureInfo.InvariantCulture);
    }

    private static CalculatorResult Failed(bool divideByZero)
        => new(false, divideByZero ? DivideByZeroMessage : InvalidMessage);

    private enum NodeKind { Number, Negate, Percent, Add, Subtract, Multiply, Divide, Of }

    private sealed class Node
    {
        public NodeKind Kind;
        public decimal Number;
        public string Literal = string.Empty;
        public Node? Left;
        public Node? Right;

        public bool HasBinary => Kind is NodeKind.Add or NodeKind.Subtract or NodeKind.Multiply or NodeKind.Divide or NodeKind.Of
            || (Left?.HasBinary ?? false) || (Right?.HasBinary ?? false);

        public bool HasOperation => HasBinary || Kind == NodeKind.Percent
            || (Left?.HasOperation ?? false) || (Right?.HasOperation ?? false);
    }

    private sealed class CalculatorException : Exception
    {
        public bool DivideByZero { get; }
        public CalculatorException(bool divideByZero) : base(divideByZero ? "divide by zero" : "invalid calculation")
        {
            DivideByZero = divideByZero;
        }
    }

    private static decimal EvaluateNode(Node node)
    {
        switch (node.Kind)
        {
            case NodeKind.Number: return node.Number;
            case NodeKind.Negate: return -EvaluateNode(node.Left!);
            case NodeKind.Percent: return EvaluateNode(node.Left!) / 100m;
            case NodeKind.Add: return EvaluateNode(node.Left!) + EvaluateNode(node.Right!);
            case NodeKind.Subtract: return EvaluateNode(node.Left!) - EvaluateNode(node.Right!);
            case NodeKind.Multiply: return EvaluateNode(node.Left!) * EvaluateNode(node.Right!);
            case NodeKind.Divide:
            {
                var denominator = EvaluateNode(node.Right!);
                if (denominator == 0m) throw new CalculatorException(divideByZero: true);
                return EvaluateNode(node.Left!) / denominator;
            }
            case NodeKind.Of: return EvaluateNode(node.Left!) * EvaluateNode(node.Right!);
            default: throw new CalculatorException(divideByZero: false);
        }
    }

    private static int Precedence(Node node) => node.Kind switch
    {
        NodeKind.Add or NodeKind.Subtract => 1,
        NodeKind.Multiply or NodeKind.Divide or NodeKind.Of => 2,
        NodeKind.Negate => 3,
        NodeKind.Percent => 4,
        _ => 5,
    };

    private static string Render(Node node)
    {
        switch (node.Kind)
        {
            case NodeKind.Number: return node.Literal;
            case NodeKind.Negate:
            {
                var operand = Render(node.Left!);
                return node.Left!.Kind is NodeKind.Add or NodeKind.Subtract or NodeKind.Multiply or NodeKind.Divide or NodeKind.Of or NodeKind.Negate
                    ? "-(" + operand + ")"
                    : "-" + operand;
            }
            case NodeKind.Percent:
            {
                var operand = Render(node.Left!);
                return Precedence(node.Left!) <= 2 ? "(" + operand + ")%" : operand + "%";
            }
            case NodeKind.Add: return RenderBinary(node, " + ");
            case NodeKind.Subtract: return RenderBinary(node, " - ");
            case NodeKind.Multiply: return RenderBinary(node, " × ");
            case NodeKind.Divide: return RenderBinary(node, " ÷ ");
            case NodeKind.Of: return RenderBinary(node, " of ");
            default: return string.Empty;
        }
    }

    private static string RenderBinary(Node node, string symbol)
    {
        var precedence = Precedence(node);
        var left = Render(node.Left!);
        if (Precedence(node.Left!) < precedence) left = "(" + left + ")";
        var right = Render(node.Right!);
        var rightPrecedence = Precedence(node.Right!);
        // Left-associative binary operators: keep parentheses on a right child of equal precedence.
        if (rightPrecedence <= precedence) right = "(" + right + ")";
        return left + symbol + right;
    }

    private sealed class ExpressionParser
    {
        private readonly string _text;
        private int _position;

        public ExpressionParser(string text) { _text = text; }

        public Node Parse()
        {
            SkipWhitespace();
            if (_position >= _text.Length) throw new CalculatorException(false);
            var node = ParseExpression(0);
            SkipWhitespace();
            if (_position < _text.Length) throw new CalculatorException(false);
            return node;
        }

        private Node ParseExpression(int depth)
        {
            if (depth > MaxDepth) throw new CalculatorException(false);
            var left = ParseTerm(depth);
            while (true)
            {
                SkipWhitespace();
                if (_position >= _text.Length) break;
                var ch = _text[_position];
                if (ch != '+' && ch != '-') break;
                _position++;
                var right = ParseTerm(depth);
                left = new Node { Kind = ch == '+' ? NodeKind.Add : NodeKind.Subtract, Left = left, Right = right };
            }
            return left;
        }

        private Node ParseTerm(int depth)
        {
            var left = ParseUnary(depth);
            while (true)
            {
                SkipWhitespace();
                if (_position >= _text.Length) break;
                var ch = _text[_position];
                if (ch == '*' || ch == '/')
                {
                    _position++;
                    var right = ParseUnary(depth);
                    left = new Node { Kind = ch == '*' ? NodeKind.Multiply : NodeKind.Divide, Left = left, Right = right };
                    continue;
                }
                if (ch == 'o' && TryConsumeWord("of"))
                {
                    // "of" is only meaningful directly after a percentage ("20% of 80"); a bare "5 of 8" is not math.
                    if (left.Kind != NodeKind.Percent) throw new CalculatorException(false);
                    var right = ParseUnary(depth);
                    left = new Node { Kind = NodeKind.Of, Left = left, Right = right };
                    continue;
                }
                break;
            }
            return left;
        }

        private Node ParseUnary(int depth)
        {
            if (depth > MaxDepth) throw new CalculatorException(false);
            SkipWhitespace();
            if (_position < _text.Length && (_text[_position] == '+' || _text[_position] == '-'))
            {
                var negative = _text[_position] == '-';
                _position++;
                var operand = ParseUnary(depth + 1);
                return negative ? new Node { Kind = NodeKind.Negate, Left = operand } : operand;
            }
            return ParsePostfix(depth);
        }

        private Node ParsePostfix(int depth)
        {
            var node = ParsePrimary(depth);
            while (true)
            {
                SkipWhitespace();
                if (_position < _text.Length && _text[_position] == '%')
                {
                    _position++;
                    node = new Node { Kind = NodeKind.Percent, Left = node };
                }
                else break;
            }
            return node;
        }

        private Node ParsePrimary(int depth)
        {
            SkipWhitespace();
            if (_position >= _text.Length) throw new CalculatorException(false);
            var ch = _text[_position];
            if (ch == '(')
            {
                _position++;
                var inner = ParseExpression(depth + 1);
                SkipWhitespace();
                if (_position >= _text.Length || _text[_position] != ')') throw new CalculatorException(false);
                _position++;
                return inner;
            }
            if (char.IsDigit(ch) || ch == '.')
            {
                var start = _position;
                while (_position < _text.Length && (char.IsDigit(_text[_position]) || _text[_position] == '.')) _position++;
                var literal = _text[start.._position];
                if (!decimal.TryParse(literal, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
                    throw new CalculatorException(false);
                return new Node { Kind = NodeKind.Number, Number = value, Literal = value.ToString(CultureInfo.InvariantCulture) };
            }
            throw new CalculatorException(false);
        }

        private void SkipWhitespace()
        {
            while (_position < _text.Length && char.IsWhiteSpace(_text[_position])) _position++;
        }

        private bool TryConsumeWord(string word)
        {
            if (_position + word.Length > _text.Length) return false;
            if (string.CompareOrdinal(_text, _position, word, 0, word.Length) != 0) return false;
            if (_position + word.Length < _text.Length && char.IsLetter(_text[_position + word.Length])) return false;
            _position += word.Length;
            return true;
        }
    }
}
