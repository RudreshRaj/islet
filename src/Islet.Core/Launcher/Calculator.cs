using System.Globalization;

namespace Islet.Core.Launcher;

// Arithmetic typed into the launcher: numbers, + - * x / % ^ and brackets. Anything else is not a calculation.
public static class Calculator
{
    public static bool TryEvaluate(string text, out double value)
    {
        value = 0;
        var input = text.Trim().TrimEnd('=').Replace(" ", "", StringComparison.Ordinal);
        if (input.Length == 0 || !input.Any(c => "+-*x×/÷%^".Contains(c)) || !input.Any(char.IsAsciiDigit))
            return false;
        if (input.Any(c => !char.IsAsciiDigit(c) && !"+-*x×/÷%^().,".Contains(c)))
            return false;

        var parser = new Parser(input.Replace(',', '.'));
        if (!parser.TryExpression(out value) || !parser.AtEnd || double.IsNaN(value) || double.IsInfinity(value))
            return false;
        return true;
    }

    public static string Format(double value) =>
        Math.Abs(value) >= 1e15 ? value.ToString("E6", CultureInfo.CurrentCulture) : Math.Round(value, 10).ToString("#,0.##########", CultureInfo.CurrentCulture);

    private sealed class Parser(string text)
    {
        private int _position;

        public bool AtEnd => _position == text.Length;

        public bool TryExpression(out double value)
        {
            if (!TryTerm(out value))
                return false;
            while (Peek() is '+' or '-')
            {
                var op = text[_position++];
                if (!TryTerm(out var right))
                    return false;
                value = op == '+' ? value + right : value - right;
            }
            return true;
        }

        private bool TryTerm(out double value)
        {
            if (!TryPower(out value))
                return false;
            while (Peek() is '*' or 'x' or '×' or '/' or '÷' or '%')
            {
                var op = text[_position++];
                if (!TryPower(out var right))
                    return false;
                value = op switch
                {
                    '/' or '÷' => value / right,
                    '%' => value % right,
                    _ => value * right,
                };
            }
            return true;
        }

        private bool TryPower(out double value)
        {
            if (!TryUnary(out value))
                return false;
            if (Peek() != '^')
                return true;
            _position++;
            if (!TryPower(out var exponent))
                return false;
            value = Math.Pow(value, exponent);
            return true;
        }

        private bool TryUnary(out double value)
        {
            if (Peek() is '-' or '+')
            {
                var negative = text[_position++] == '-';
                if (!TryUnary(out value))
                    return false;
                value = negative ? -value : value;
                return true;
            }
            return TryAtom(out value);
        }

        private bool TryAtom(out double value)
        {
            value = 0;
            if (Peek() == '(')
            {
                _position++;
                if (!TryExpression(out value) || Peek() != ')')
                    return false;
                _position++;
                return true;
            }
            var start = _position;
            while (_position < text.Length && (char.IsAsciiDigit(text[_position]) || text[_position] == '.'))
                _position++;
            return _position > start && double.TryParse(text.AsSpan(start, _position - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
        }

        private char Peek() => _position < text.Length ? text[_position] : '\0';
    }
}
