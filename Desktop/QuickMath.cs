using System;
using System.Globalization;
using System.Linq;

namespace KillerShell.Desktop
{
    /// <summary>Works out a typed sum: + - * / ^, brackets and percentages. Anything that isn't wholly a sum has no answer.</summary>
    internal sealed class QuickMath
    {
        private const int Longest = 200;   // also how deep the brackets can go

        private readonly string _text;
        private readonly char _point, _group;
        private int _at;
        private bool _works, _percent;   // a step was taken; the last term was a bare percentage

        private QuickMath(string text, CultureInfo culture)
        {
            _text = text;
            _point = culture.NumberFormat.NumberDecimalSeparator == "," ? ',' : '.';
            _group = _point == ',' ? '.' : ',';
        }

        /// <summary>The answer as the culture writes numbers, or null when this isn't a sum.</summary>
        internal static string? Answer(string typed, CultureInfo culture)
        {
            string text = string.Concat(typed.Where(c => !char.IsWhiteSpace(c))).TrimStart('=')
                .Replace('×', '*').Replace('÷', '/').Replace('\u2212', '-');   // the minus sign that isn't a hyphen
            if (text.Length is 0 or > Longest) return null;
            var sum = new QuickMath(text, culture);
            if (sum.Sum() is not { } value || sum._at < text.Length || !sum._works || double.IsNaN(value) || double.IsInfinity(value)) return null;
            if (value == 0) value = 0;   // never "-0"
            return value.ToString("G15", culture);
        }

        private bool Take(char c)
        {
            if (_at >= _text.Length || _text[_at] != c) return false;
            _at++;
            return true;
        }

        private double? Sum()
        {
            if (Product() is not { } total) return null;
            while (true)
            {
                int sign = Take('+') ? 1 : Take('-') ? -1 : 0;
                if (sign == 0) return total;
                _works = true;
                if (Product() is not { } next) return null;
                total += sign * (_percent ? total * next : next);
                _percent = false;
            }
        }

        private double? Product()
        {
            if (Signed() is not { } total) return null;
            while (true)
            {
                char step = Take('*') ? '*' : Take('/') ? '/' : Take('%') ? '%' : ' ';
                if (step == ' ') return total;
                _works = true;
                if (Signed() is not { } next) return null;
                total = step switch { '*' => total * next, '/' => total / next, _ => total % next };
                _percent = false;
            }
        }

        // The sign waits for the power, so -2^2 is -4.
        private double? Signed() => Take('-') ? -Signed() : Take('+') ? Signed() : Power();

        private double? Power()
        {
            if (Value() is not { } value) return null;
            _percent = false;
            if (Take('^'))
            {
                _works = true;
                return Signed() is { } power ? Math.Pow(value, power) : null;
            }
            // A % with a number after it is the remainder, which Product takes.
            if (_at < _text.Length && _text[_at] == '%' && (_at + 1 == _text.Length || !(char.IsDigit(_text[_at + 1]) || _text[_at + 1] == '(')))
            {
                _at++;
                _works = _percent = true;
                value /= 100;
            }
            return value;
        }

        private double? Value()
        {
            if (Take('('))
                return Sum() is { } inside && Take(')') ? inside : null;
            int from = _at;
            while (_at < _text.Length && (_text[_at] is >= '0' and <= '9' || _text[_at] == _point || _text[_at] == _group)) _at++;
            string number = _text.Substring(from, _at - from);
            // The other separator parts the thousands when it stands where they do, and is a decimal point when it can't be.
            string[] groups = number.Split(_point)[0].Split(_group);
            if (groups.Length > 1 && groups[0].Length is > 0 and <= 3 && groups.Skip(1).All(part => part.Length == 3)) number = number.Replace(_group.ToString(), "");
            else if (groups.Length == 2 && number.IndexOf(_point) < 0) number = number.Replace(_group, _point);
            return double.TryParse(number.Replace(_point, '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) ? value : null;
        }
    }
}
