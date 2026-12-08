#nullable enable

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Calculators;

public static class AgeBenefit
{
    public const string BandFlat = "Flat Amount";
    public const string BandMultiple = "Salary Multiple";

    private static readonly string[] BandKinds = [BandFlat, BandMultiple];
    private static readonly Regex SalaryPattern = new(
        @"\bsalary\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static int AgeOn(DateOnly dob, DateOnly calculationDate, bool nextBirthday = false)
    {
        var age = calculationDate.Year - dob.Year;
        if (BirthdayIn(dob, calculationDate.Year) > calculationDate)
        {
            age--;
        }

        return nextBirthday ? age + 1 : age;
    }

    public static string? ValidateBands(IReadOnlyList<AgeBand>? bands)
    {
        var rows = bands ?? [];
        var structural = AgeBandValidation.ValidateInclusiveRanges(
            rows.Select(band => new AgeBandRange(MinAge: band.MinAge, MaxAge: band.MaxAge)),
            startAttr: "min_age",
            endAttr: "max_age",
            requireAtLeastOne: true,
            requireWholeAges: true,
            allowGaps: true);

        if (structural.Count > 0)
        {
            var first = structural[0];
            return first.Message.Contains("overlaps", StringComparison.Ordinal)
                ? "The age bands overlap."
                : first.Message;
        }

        for (var index = 0; index < rows.Count; index++)
        {
            var band = rows[index];
            if (!BandKinds.Contains(band.Kind, StringComparer.Ordinal))
            {
                return $"Band {index + 1} type must be one of: {string.Join(", ", BandKinds)}.";
            }

            if (band.Value < 0 || (band.Cap ?? 0) < 0)
            {
                return "Ages and values cannot be negative.";
            }
        }

        return null;
    }

    public static AgeBand? BandFor(int age, IEnumerable<AgeBand> bands)
    {
        ArgumentNullException.ThrowIfNull(bands);
        foreach (var band in bands)
        {
            if (band.MinAge <= age && age <= band.MaxAge)
            {
                return band;
            }
        }

        return null;
    }

    public static double? CoverFromBand(AgeBand band, double? salary)
    {
        ArgumentNullException.ThrowIfNull(band);
        if (band.Kind == BandFlat)
        {
            return (double)band.Value;
        }

        if (salary is null || salary.Value < 0)
        {
            return null;
        }

        return ApplyCap(salary.Value * band.Value, band.Cap);
    }

    public static double ApplyCap(double value, double? cap) =>
        cap.HasValue && cap.Value != 0 && value > cap.Value
            ? (double)cap.Value
            : (double)value;

    public static bool FormulaUsesSalary(string? expression) =>
        SalaryPattern.IsMatch(expression ?? string.Empty);

    public static double EvalFormula(string? expression, double age, double salary)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            throw new FormulaError("Enter a formula.");
        }

        FormulaExpression syntax;
        try
        {
            syntax = new FormulaParser(NormalizeFormula(expression)).Parse();
        }
        catch (FormulaSyntaxException)
        {
            throw new FormulaError("The formula could not be understood.");
        }

        FormulaValue result;
        try
        {
            result = Evaluate(syntax, age, salary);
        }
        catch (ArgumentException)
        {
            throw new FormulaError("The formula could not be understood.");
        }
        catch (OverflowException)
        {
            throw new FormulaError("The formula could not be understood.");
        }

        if (result.IsBoolean || double.IsNaN(result.Number))
        {
            throw new FormulaError("The formula did not produce a number.");
        }

        return result.Number;
    }

    public static (Func<int, double?, double?> Calculator, bool NeedsSalary) MakeBandCalculator(
        IReadOnlyList<AgeBand> bands)
    {
        ArgumentNullException.ThrowIfNull(bands);
        var needsSalary = bands.Any(band => band.Kind == BandMultiple);
        double? Calculate(int age, double? salary)
        {
            var band = BandFor(age, bands);
            return band is null ? null : CoverFromBand(band, salary);
        }

        return (Calculate, needsSalary);
    }

    public static (Func<int, double?, double?> Calculator, bool NeedsSalary) MakeFormulaCalculator(
        string? expression,
        double? cap)
    {
        var needsSalary = FormulaUsesSalary(expression);
        double? Calculate(int age, double? salary)
        {
            try
            {
                return ApplyCap(
                    EvalFormula(expression, age, salary ?? 0),
                    cap);
            }
            catch (FormulaError)
            {
                return null;
            }
        }

        return (Calculate, needsSalary);
    }

    public static ComputeResult Compute(
        IEnumerable<AgeBenefitMember> rows,
        int categoryFlag,
        DateOnly calculationDate,
        bool nextBirthday,
        Func<int, double?, double?> calculator,
        bool needsSalary)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(calculator);
        var matched = new List<int>();
        var values = new Dictionary<int, double>();
        var index = 0;
        foreach (var member in rows)
        {
            if (member.CategoryFlag != categoryFlag)
            {
                index++;
                continue;
            }

            matched.Add(index);
            var dob = Coerce.ParseDate(member.Dob);
            if (dob is null || dob.Value > calculationDate)
            {
                index++;
                continue;
            }

            var salary = member.Salary;
            if (needsSalary && (salary is null || salary.Value < 0))
            {
                index++;
                continue;
            }

            var value = calculator(AgeOn(dob.Value, calculationDate, nextBirthday), salary);
            if (value is not null)
            {
                values[index] = value.Value;
            }

            index++;
        }

        return new ComputeResult(matched, values);
    }

    private static DateOnly BirthdayIn(DateOnly dob, int year) =>
        dob.Month == 2 && dob.Day == 29 && !IsLeap(year)
            ? new DateOnly(year, 2, 28)
            : new DateOnly(year, dob.Month, dob.Day);

    private static bool IsLeap(int year) =>
        year % 400 == 0 || year % 4 == 0 && year % 100 != 0;

    private static string NormalizeFormula(string expression)
    {
        var normalized = expression.Trim();
        if (normalized.StartsWith('='))
        {
            normalized = normalized[1..];
        }

        normalized = normalized.Replace("^", "**", StringComparison.Ordinal)
            .Replace("<>", "!=", StringComparison.Ordinal);
        var result = new StringBuilder(normalized.Length);
        for (var index = 0; index < normalized.Length; index++)
        {
            if (normalized[index] == '='
                && (index == 0 || normalized[index - 1] is not ('<' or '>' or '!' or '='))
                && (index + 1 == normalized.Length || normalized[index + 1] != '='))
            {
                result.Append("==");
            }
            else
            {
                result.Append(normalized[index]);
            }
        }

        return result.ToString();
    }

    private static FormulaValue Evaluate(
        FormulaExpression expression,
        double age,
        double salary)
    {
        switch (expression)
        {
            case NumberExpression number:
                return FormulaValue.Numeric(number.Value);
            case BooleanExpressionLiteral:
            case StringExpression:
                throw new FormulaError("Only numbers are allowed in a formula.");
            case NameExpression name:
                return name.Name.ToLowerInvariant() switch
                {
                    "age" => FormulaValue.Numeric(age),
                    "salary" => FormulaValue.Numeric(salary),
                    _ => throw new FormulaError(
                        $"Unknown name '{name.Name}'. Use age and salary.")
                };
            case UnaryExpression unary:
            {
                var operand = Evaluate(unary.Operand, age, salary);
                return unary.Operator switch
                {
                    "+" => FormulaValue.Numeric(operand.AsNumber),
                    "-" => FormulaValue.Numeric(-operand.AsNumber),
                    "not" => FormulaValue.Boolean(!operand.IsTruthy),
                    _ => throw new FormulaError("Unsupported expression.")
                };
            }
            case BinaryExpression binary:
                return EvaluateBinary(binary, age, salary);
            case BooleanOperationExpression booleanOperation:
            {
                var values = booleanOperation.Values
                    .Select(value => Evaluate(value, age, salary))
                    .ToArray();
                return FormulaValue.Boolean(booleanOperation.Operator == "and"
                    ? values.All(value => value.IsTruthy)
                    : values.Any(value => value.IsTruthy));
            }
            case ComparisonExpression comparison:
                return EvaluateComparison(comparison, age, salary);
            case ConditionalExpression conditional:
                return Evaluate(conditional.Test, age, salary).IsTruthy
                    ? Evaluate(conditional.WhenTrue, age, salary)
                    : Evaluate(conditional.WhenFalse, age, salary);
            case CallExpression call:
                return EvaluateCall(call, age, salary);
            case AttributeExpression:
                throw new FormulaError("Unsupported expression.");
            case UnsupportedCallExpression:
                throw new FormulaError("Only simple function calls are allowed.");
            default:
                throw new FormulaError("Unsupported expression.");
        }
    }

    private static FormulaValue EvaluateBinary(
        BinaryExpression expression,
        double age,
        double salary)
    {
        var left = Evaluate(expression.Left, age, salary).AsNumber;
        var right = Evaluate(expression.Right, age, salary).AsNumber;
        return expression.Operator switch
        {
            "+" => FormulaValue.Numeric(left + right),
            "-" => FormulaValue.Numeric(left - right),
            "*" => FormulaValue.Numeric(left * right),
            "/" => right == 0
                ? throw new FormulaError("The formula divides by zero.")
                : FormulaValue.Numeric(left / right),
            "%" => FormulaValue.Numeric(PythonRemainder(left, right)),
            "**" => FormulaValue.Numeric(PythonPower(left, right)),
            _ => throw new FormulaError("Unsupported expression.")
        };
    }

    private static double PythonRemainder(double left, double right)
    {
        if (right == 0)
        {
            throw new FormulaError("The formula divides by zero.");
        }

        var remainder = left % right;
        if (remainder != 0 && (remainder < 0) != (right < 0))
        {
            remainder += right;
        }

        return remainder;
    }

    private static double PythonPower(double left, double right)
    {
        if (left == 0 && right < 0)
        {
            throw new FormulaError("The formula divides by zero.");
        }

        var result = Math.Pow(left, right);
        if (double.IsInfinity(result))
        {
            throw new OverflowException("The formula result is too large.");
        }

        return result;
    }

    private static FormulaValue EvaluateComparison(
        ComparisonExpression expression,
        double age,
        double salary)
    {
        var left = Evaluate(expression.Left, age, salary);
        foreach (var (comparisonOperator, rightExpression) in expression.Comparisons)
        {
            var right = Evaluate(rightExpression, age, salary);
            var first = left.AsNumber;
            var second = right.AsNumber;
            var matched = comparisonOperator switch
            {
                "<" => first < second,
                "<=" => first <= second,
                ">" => first > second,
                ">=" => first >= second,
                "==" => first == second,
                "!=" => first != second,
                _ => throw new FormulaError("Unsupported comparison in formula.")
            };
            if (!matched)
            {
                return FormulaValue.Boolean(false);
            }

            left = right;
        }

        return FormulaValue.Boolean(true);
    }

    private static FormulaValue EvaluateCall(
        CallExpression call,
        double age,
        double salary)
    {
        var name = call.Name.ToLowerInvariant();
        if (name is not ("if" or "min" or "max" or "round" or "abs" or "and" or "or" or "not"))
        {
            throw new FormulaError($"Unknown or unsupported function '{call.Name}'.");
        }

        var arguments = call.Arguments
            .Select(argument => Evaluate(argument, age, salary))
            .ToArray();
        switch (name)
        {
            case "if":
                RequireArgumentCount(name, arguments, 3);
                return arguments[0].IsTruthy ? arguments[1] : arguments[2];
            case "min":
                return FormulaValue.Numeric(Aggregate(name, arguments, Math.Min));
            case "max":
                return FormulaValue.Numeric(Aggregate(name, arguments, Math.Max));
            case "round":
                if (arguments.Length is < 1 or > 2)
                {
                    throw new FormulaError("Unknown or unsupported function 'round'.");
                }

                if (arguments.Length == 1)
                {
                    return FormulaValue.Numeric(Math.Round(
                        arguments[0].AsNumber,
                        MidpointRounding.ToEven));
                }

                var digitsValue = arguments[1].AsNumber;
                if (digitsValue != Math.Truncate(digitsValue))
                {
                    throw new FormulaError("The formula did not produce a number.");
                }

                var digits = Math.Clamp((int)Math.Clamp(digitsValue, int.MinValue, int.MaxValue), -15, 15);
                return FormulaValue.Numeric(Math.Round(
                    arguments[0].AsNumber,
                    digits,
                    MidpointRounding.ToEven));
            case "abs":
                RequireArgumentCount(name, arguments, 1);
                return FormulaValue.Numeric(Math.Abs(arguments[0].AsNumber));
            case "and":
                return FormulaValue.Boolean(arguments.All(argument => argument.IsTruthy));
            case "or":
                return FormulaValue.Boolean(arguments.Any(argument => argument.IsTruthy));
            case "not":
                RequireArgumentCount(name, arguments, 1);
                return FormulaValue.Boolean(!arguments[0].IsTruthy);
            default:
                throw new FormulaError($"Unknown or unsupported function '{call.Name}'.");
        }
    }

    private static double Aggregate(
        string name,
        IReadOnlyList<FormulaValue> values,
        Func<double, double, double> aggregate)
    {
        if (values.Count == 0)
        {
            throw new ArgumentException($"{name} expected at least 1 argument, got 0.");
        }

        if (values.Count == 1)
        {
            throw new ArgumentException("A single numeric argument is not iterable.");
        }

        var result = values[0].AsNumber;
        for (var index = 1; index < values.Count; index++)
        {
            result = aggregate(result, values[index].AsNumber);
        }

        return result;
    }

    private static void RequireArgumentCount(
        string name,
        IReadOnlyCollection<FormulaValue> arguments,
        int expected)
    {
        if (arguments.Count != expected)
        {
            throw new FormulaError($"Unknown or unsupported function '{name}'.");
        }
    }

    private static FormulaToken[] Tokenize(string expression)
    {
        var tokens = new List<FormulaToken>();
        var index = 0;
        while (index < expression.Length)
        {
            var current = expression[index];
            if (char.IsWhiteSpace(current))
            {
                index++;
                continue;
            }

            if (char.IsDigit(current) || current == '.'
                && index + 1 < expression.Length
                && char.IsDigit(expression[index + 1]))
            {
                var match = Regex.Match(
                    expression[index..],
                    @"(?:\d(?:_?\d)*(?:\.(?:\d(?:_?\d)*)?)?|\.\d(?:_?\d)*)(?:[eE][+-]?\d(?:_?\d)*)?",
                    RegexOptions.CultureInvariant);
                var normalizedNumber = match.Success
                    ? match.Value.Replace("_", string.Empty, StringComparison.Ordinal)
                    : string.Empty;
                if (!match.Success
                    || !double.TryParse(
                        normalizedNumber,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out var number))
                {
                    throw new FormulaSyntaxException();
                }

                tokens.Add(new FormulaToken(FormulaTokenKind.Number, match.Value, number));
                index += match.Length;
                continue;
            }

            if (char.IsLetter(current) || current == '_')
            {
                var start = index++;
                while (index < expression.Length
                    && (char.IsLetterOrDigit(expression[index]) || expression[index] == '_'))
                {
                    index++;
                }

                tokens.Add(new FormulaToken(
                    FormulaTokenKind.Identifier,
                    expression[start..index]));
                continue;
            }

            if (current == '(')
            {
                tokens.Add(new FormulaToken(FormulaTokenKind.LeftParen, "("));
                index++;
                continue;
            }

            if (current == ')')
            {
                tokens.Add(new FormulaToken(FormulaTokenKind.RightParen, ")"));
                index++;
                continue;
            }

            if (current == ',')
            {
                tokens.Add(new FormulaToken(FormulaTokenKind.Comma, ","));
                index++;
                continue;
            }

            if (current == '.')
            {
                tokens.Add(new FormulaToken(FormulaTokenKind.Dot, "."));
                index++;
                continue;
            }

            if (current is '\'' or '"')
            {
                var quote = current;
                var start = index++;
                var closed = false;
                while (index < expression.Length)
                {
                    if (expression[index] == '\\')
                    {
                        index += 2;
                        continue;
                    }

                    if (expression[index] == quote)
                    {
                        index++;
                        closed = true;
                        break;
                    }

                    if (expression[index] is '\r' or '\n')
                    {
                        throw new FormulaSyntaxException();
                    }

                    index++;
                }

                if (!closed)
                {
                    throw new FormulaSyntaxException();
                }

                tokens.Add(new FormulaToken(
                    FormulaTokenKind.String,
                    expression[start..index]));
                continue;
            }

            var twoCharacters = index + 1 < expression.Length
                ? expression.Substring(index, 2)
                : string.Empty;
            if (twoCharacters is "**" or "<=" or ">=" or "==" or "!=")
            {
                tokens.Add(new FormulaToken(FormulaTokenKind.Operator, twoCharacters));
                index += 2;
                continue;
            }

            if (current is '+' or '-' or '*' or '/' or '%' or '<' or '>')
            {
                tokens.Add(new FormulaToken(FormulaTokenKind.Operator, current.ToString()));
                index++;
                continue;
            }

            throw new FormulaSyntaxException();
        }

        tokens.Add(new FormulaToken(FormulaTokenKind.End, string.Empty));
        return [.. tokens];
    }

    private readonly record struct FormulaValue(
        double Number,
        bool BooleanValue,
        bool IsBoolean)
    {
        public double AsNumber => IsBoolean ? BooleanValue ? 1 : 0 : Number;

        public bool IsTruthy => IsBoolean ? BooleanValue : Number != 0;

        public static FormulaValue Numeric(double value) => new(value, false, false);

        public static FormulaValue Boolean(bool value) => new(value ? 1 : 0, value, true);
    }

    private abstract record FormulaExpression;

    private sealed record NumberExpression(double Value) : FormulaExpression;

    private sealed record BooleanExpressionLiteral(bool Value) : FormulaExpression;

    private sealed record StringExpression : FormulaExpression;

    private sealed record NameExpression(string Name) : FormulaExpression;

    private sealed record AttributeExpression(
        FormulaExpression Target,
        string Name) : FormulaExpression;

    private sealed record UnsupportedCallExpression(
        FormulaExpression Target,
        IReadOnlyList<FormulaExpression> Arguments) : FormulaExpression;

    private sealed record UnaryExpression(
        string Operator,
        FormulaExpression Operand) : FormulaExpression;

    private sealed record BinaryExpression(
        string Operator,
        FormulaExpression Left,
        FormulaExpression Right) : FormulaExpression;

    private sealed record BooleanOperationExpression(
        string Operator,
        IReadOnlyList<FormulaExpression> Values) : FormulaExpression;

    private sealed record ComparisonExpression(
        FormulaExpression Left,
        IReadOnlyList<(string Operator, FormulaExpression Right)> Comparisons)
        : FormulaExpression;

    private sealed record ConditionalExpression(
        FormulaExpression Test,
        FormulaExpression WhenTrue,
        FormulaExpression WhenFalse) : FormulaExpression;

    private sealed record CallExpression(
        string Name,
        IReadOnlyList<FormulaExpression> Arguments) : FormulaExpression;

    private enum FormulaTokenKind
    {
        Number,
        String,
        Identifier,
        Operator,
        LeftParen,
        RightParen,
        Comma,
        Dot,
        End
    }

    private readonly record struct FormulaToken(
        FormulaTokenKind Kind,
        string Text,
        double Number = 0);

    private sealed class FormulaParser
    {
        private readonly FormulaToken[] _tokens;
        private int _position;

        public FormulaParser(string expression)
        {
            _tokens = Tokenize(expression);
        }

        public FormulaExpression Parse()
        {
            var expression = ParseConditional();
            if (Current.Kind != FormulaTokenKind.End)
            {
                throw new FormulaSyntaxException();
            }

            return expression;
        }

        private FormulaExpression ParseConditional()
        {
            var whenTrue = ParseOr();
            if (!MatchKeyword("if"))
            {
                return whenTrue;
            }

            var test = ParseOr();
            if (!MatchKeyword("else"))
            {
                throw new FormulaSyntaxException();
            }

            return new ConditionalExpression(test, whenTrue, ParseConditional());
        }

        private FormulaExpression ParseOr()
        {
            var values = new List<FormulaExpression> { ParseAnd() };
            while (MatchKeyword("or"))
            {
                values.Add(ParseAnd());
            }

            return values.Count == 1
                ? values[0]
                : new BooleanOperationExpression("or", values);
        }

        private FormulaExpression ParseAnd()
        {
            var values = new List<FormulaExpression> { ParseNot() };
            while (MatchKeyword("and"))
            {
                values.Add(ParseNot());
            }

            return values.Count == 1
                ? values[0]
                : new BooleanOperationExpression("and", values);
        }

        private FormulaExpression ParseNot()
        {
            if (Current is { Kind: FormulaTokenKind.Identifier, Text: "not" }
                && Peek(1).Kind != FormulaTokenKind.LeftParen)
            {
                _position++;
                return new UnaryExpression("not", ParseNot());
            }

            return ParseComparison();
        }

        private FormulaExpression ParseComparison()
        {
            var left = ParseAdditive();
            var comparisons = new List<(string Operator, FormulaExpression Right)>();
            while (TryConsumeComparisonOperator(out var comparisonOperator))
            {
                comparisons.Add((comparisonOperator, ParseAdditive()));
            }

            return comparisons.Count == 0
                ? left
                : new ComparisonExpression(left, comparisons);
        }

        private FormulaExpression ParseAdditive()
        {
            var expression = ParseMultiplicative();
            while (Current.Kind == FormulaTokenKind.Operator && Current.Text is "+" or "-")
            {
                var operation = Current.Text;
                _position++;
                expression = new BinaryExpression(operation, expression, ParseMultiplicative());
            }

            return expression;
        }

        private FormulaExpression ParseMultiplicative()
        {
            var expression = ParseFactor();
            while (Current.Kind == FormulaTokenKind.Operator
                && Current.Text is "*" or "/" or "%")
            {
                var operation = Current.Text;
                _position++;
                expression = new BinaryExpression(operation, expression, ParseFactor());
            }

            return expression;
        }

        private FormulaExpression ParseFactor()
        {
            if (Current.Kind == FormulaTokenKind.Operator && Current.Text is "+" or "-")
            {
                var operation = Current.Text;
                _position++;
                return new UnaryExpression(operation, ParseFactor());
            }

            return ParsePower();
        }

        private FormulaExpression ParsePower()
        {
            var expression = ParsePrimary();
            if (MatchOperator("**"))
            {
                expression = new BinaryExpression("**", expression, ParseFactor());
            }

            return expression;
        }

        private FormulaExpression ParsePrimary()
        {
            FormulaExpression expression;
            if (Current.Kind == FormulaTokenKind.Number)
            {
                var value = Current.Number;
                _position++;
                expression = new NumberExpression(value);
            }
            else if (Current.Kind == FormulaTokenKind.String)
            {
                _position++;
                expression = new StringExpression();
            }
            else if (Current.Kind == FormulaTokenKind.Identifier)
            {
                var name = Current.Text;
                _position++;
                if (name == "True")
                {
                    expression = new BooleanExpressionLiteral(true);
                }
                else if (name == "False")
                {
                    expression = new BooleanExpressionLiteral(false);
                }
                else
                {
                    expression = new NameExpression(name);
                }
            }
            else if (Current.Kind == FormulaTokenKind.LeftParen)
            {
                _position++;
                var groupedExpression = ParseConditional();
                Expect(FormulaTokenKind.RightParen);
                return ParsePostfix(groupedExpression);
            }
            else
            {
                throw new FormulaSyntaxException();
            }

            return ParsePostfix(expression);
        }

        private FormulaExpression ParsePostfix(FormulaExpression expression)
        {
            while (true)
            {
                if (Current.Kind == FormulaTokenKind.Dot)
                {
                    _position++;
                    if (Current.Kind != FormulaTokenKind.Identifier)
                    {
                        throw new FormulaSyntaxException();
                    }

                    expression = new AttributeExpression(expression, Current.Text);
                    _position++;
                    continue;
                }

                if (Current.Kind == FormulaTokenKind.LeftParen)
                {
                    var arguments = ParseCallArguments();
                    expression = expression is NameExpression name
                        ? new CallExpression(name.Name, arguments)
                        : new UnsupportedCallExpression(expression, arguments);
                    continue;
                }

                return expression;
            }
        }

        private IReadOnlyList<FormulaExpression> ParseCallArguments()
        {
            _position++;
            var arguments = new List<FormulaExpression>();
            if (Current.Kind != FormulaTokenKind.RightParen)
            {
                while (true)
                {
                    arguments.Add(ParseConditional());
                    if (Current.Kind != FormulaTokenKind.Comma)
                    {
                        break;
                    }

                    _position++;
                    if (Current.Kind == FormulaTokenKind.RightParen)
                    {
                        break;
                    }
                }
            }

            Expect(FormulaTokenKind.RightParen);
            return arguments;
        }

        private bool TryConsumeComparisonOperator(out string comparisonOperator)
        {
            if (Current.Kind == FormulaTokenKind.Operator
                && Current.Text is "<" or "<=" or ">" or ">=" or "==" or "!=")
            {
                comparisonOperator = Current.Text;
                _position++;
                return true;
            }

            if (Current.Kind == FormulaTokenKind.Identifier
                && Current.Text is "in" or "is")
            {
                comparisonOperator = Current.Text;
                _position++;
                if (comparisonOperator == "is"
                    && Current is { Kind: FormulaTokenKind.Identifier, Text: "not" })
                {
                    comparisonOperator = "is not";
                    _position++;
                }

                return true;
            }

            if (Current is { Kind: FormulaTokenKind.Identifier, Text: "not" }
                && Peek(1) is { Kind: FormulaTokenKind.Identifier, Text: "in" })
            {
                comparisonOperator = "not in";
                _position += 2;
                return true;
            }

            comparisonOperator = string.Empty;
            return false;
        }

        private bool MatchKeyword(string keyword)
        {
            if (Current.Kind == FormulaTokenKind.Identifier && Current.Text == keyword)
            {
                _position++;
                return true;
            }

            return false;
        }

        private bool MatchOperator(string operation)
        {
            if (Current.Kind == FormulaTokenKind.Operator && Current.Text == operation)
            {
                _position++;
                return true;
            }

            return false;
        }

        private void Expect(FormulaTokenKind kind)
        {
            if (Current.Kind != kind)
            {
                throw new FormulaSyntaxException();
            }

            _position++;
        }

        private FormulaToken Current => _tokens[_position];

        private FormulaToken Peek(int offset) =>
            _tokens[Math.Min(_position + offset, _tokens.Length - 1)];
    }

    private sealed class FormulaSyntaxException : Exception
    {
    }
}
