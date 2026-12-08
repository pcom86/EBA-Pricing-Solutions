#nullable enable

using TenderTool.Domain.Calculators;

namespace TenderTool.Tests.Calculators;

public sealed class AgeBenefitTests
{
    [Fact]
    public void AgeUsesLastOrNextBirthdayAndMovesLeapDayToFebruaryTwentyEight()
    {
        var dob = new DateOnly(1980, 6, 15);
        Assert.Equal(45, AgeBenefit.AgeOn(dob, new DateOnly(2026, 4, 1)));
        Assert.Equal(46, AgeBenefit.AgeOn(dob, new DateOnly(2026, 6, 15)));
        Assert.Equal(46, AgeBenefit.AgeOn(dob, new DateOnly(2026, 4, 1), true));

        var leapDob = new DateOnly(2000, 2, 29);
        Assert.Equal(26, AgeBenefit.AgeOn(leapDob, new DateOnly(2026, 2, 28)));
        Assert.Equal(25, AgeBenefit.AgeOn(leapDob, new DateOnly(2026, 2, 27)));
    }

    [Fact]
    public void BandsValidateRangesBeforeKindAndValueRules()
    {
        var bands = new[]
        {
            new AgeBand(0, 40, AgeBenefit.BandFlat, 100000),
            new AgeBand(41, 65, AgeBenefit.BandMultiple, 3, 500000)
        };
        Assert.Null(AgeBenefit.ValidateBands(bands));
        Assert.Equal(100000, AgeBenefit.BandFor(30, bands)?.Value);
        Assert.Null(AgeBenefit.BandFor(70, bands));
        Assert.Equal(
            "The age bands overlap.",
            AgeBenefit.ValidateBands(
            [
                new(0, 50, AgeBenefit.BandFlat, 1),
                new(40, 60, AgeBenefit.BandFlat, 2)
            ]));
        Assert.Equal(
            "Add at least one age band.",
            AgeBenefit.ValidateBands([]));
        Assert.Equal(
            "Band 1 start age must not exceed its end age.",
            AgeBenefit.ValidateBands([new(60, 40)]));
        Assert.Equal(
            "Band 1 type must be one of: Flat Amount, Salary Multiple.",
            AgeBenefit.ValidateBands([new(0, 10, "Other")]));
        Assert.Equal(
            "Band 1 start age must be a whole number.",
            AgeBenefit.ValidateBands([new(0.5, 10)]));
        Assert.Equal(
            "Ages and values cannot be negative.",
            AgeBenefit.ValidateBands([new(0, 10, AgeBenefit.BandFlat, -1)]));
    }

    [Fact]
    public void BandCoverUsesFirstInclusiveMatchAndAppliesOnlyPositiveCaps()
    {
        var flat = new AgeBand(0, 99, AgeBenefit.BandFlat, 250000);
        Assert.Equal(250000, AgeBenefit.CoverFromBand(flat, null));

        var multiple = new AgeBand(0, 99, AgeBenefit.BandMultiple, 3, 500000);
        Assert.Equal(300000, AgeBenefit.CoverFromBand(multiple, 100000));
        Assert.Equal(500000, AgeBenefit.CoverFromBand(multiple, 250000));
        Assert.Null(AgeBenefit.CoverFromBand(multiple, null));
        Assert.Null(AgeBenefit.CoverFromBand(multiple, -1));
        Assert.Equal(400000, AgeBenefit.ApplyCap(400000, 0));
        Assert.Equal(400000, AgeBenefit.ApplyCap(400000, null));
        Assert.Equal(-2, AgeBenefit.ApplyCap(1, -2));

        var first = new AgeBand(10, 20, AgeBenefit.BandFlat, 100);
        var second = new AgeBand(15, 25, AgeBenefit.BandFlat, 200);
        Assert.Equal(100, AgeBenefit.BandFor(15, [first, second])?.Value);
    }

    [Fact]
    public void FormulaNormalizationFunctionsAndSalaryDetectionMatchPython()
    {
        Assert.Equal(300000, AgeBenefit.EvalFormula("salary*3", 40, 100000));
        Assert.Equal(
            300000,
            AgeBenefit.EvalFormula("IF(age<50, salary*3, salary*2)", 40, 100000));
        Assert.Equal(
            200000,
            AgeBenefit.EvalFormula("IF(age<50, salary*3, salary*2)", 60, 100000));
        Assert.Equal(500000, AgeBenefit.EvalFormula("MIN(salary*3, 500000)", 40, 250000));
        Assert.Equal(200000, AgeBenefit.EvalFormula("=salary * 2", 40, 100000));
        Assert.Equal(8, AgeBenefit.EvalFormula("2^3", 40, 100000));
        Assert.Equal(3, AgeBenefit.EvalFormula("age if age < 50 else salary", 3, 100000));
        Assert.Equal(2, AgeBenefit.EvalFormula("round(2.5)", 40, 100000));
        Assert.Equal(4, AgeBenefit.EvalFormula("abs(-4)", 40, 100000));
        Assert.Equal(2, AgeBenefit.EvalFormula("min(4, 2, 3)", 40, 100000));
        Assert.Equal(4, AgeBenefit.EvalFormula("max(4, 2, 3)", 40, 100000));
        Assert.Equal(2, AgeBenefit.EvalFormula("age % 3", 5, 100000));
        Assert.Equal(1, AgeBenefit.EvalFormula("if(age=2, 1, 0)", 2, 100000));
        Assert.False(AgeBenefit.FormulaUsesSalary("age*2"));
        Assert.True(AgeBenefit.FormulaUsesSalary("IF(age>1, SALARY, 0)"));
    }

    [Fact]
    public void FormulaBooleanAndConditionalExpressionsMatchPythonTruthiness()
    {
        Assert.Equal(8, AgeBenefit.EvalFormula("8 if age > 1 and salary > 0 else 0", 8, 100));
        Assert.Equal(1, AgeBenefit.EvalFormula("1 if not age else 0", 0, 100));
        Assert.Equal(7, AgeBenefit.EvalFormula("if(age, 7, 9)", 2, 100));
        Assert.Throws<FormulaError>(() => AgeBenefit.EvalFormula("min(True, 2)", 2, 100));
        Assert.Equal(4, AgeBenefit.EvalFormula("round(2.5, 0) + 2", 2, 100));
    }

    [Fact]
    public void FormulaRejectsUnsafeMalformedAndNonNumericExpressionsWithPythonMessages()
    {
        var unsupported = new[]
        {
            "__import__('os')",
            "open('x')",
            "age.__class__",
            "foo(age)"
        };
        foreach (var formula in unsupported)
        {
            Assert.Throws<FormulaError>(() => AgeBenefit.EvalFormula(formula, 30, 1000));
        }

        Assert.Equal(
            "The formula divides by zero.",
            Assert.Throws<FormulaError>(() => AgeBenefit.EvalFormula("1/0", 30, 1000)).Message);
        Assert.Equal(
            "The formula could not be understood.",
            Assert.Throws<FormulaError>(() => AgeBenefit.EvalFormula("age +", 30, 1000)).Message);
        Assert.Equal(
            "Enter a formula.",
            Assert.Throws<FormulaError>(() => AgeBenefit.EvalFormula("  ", 30, 1000)).Message);
        Assert.Equal(
            "Only numbers are allowed in a formula.",
            Assert.Throws<FormulaError>(() => AgeBenefit.EvalFormula("True", 30, 1000)).Message);
        Assert.Equal(
            "Only numbers are allowed in a formula.",
            Assert.Throws<FormulaError>(() => AgeBenefit.EvalFormula("'x'", 30, 1000)).Message);
        Assert.Equal(
            "Unknown name 'foo'. Use age and salary.",
            Assert.Throws<FormulaError>(() => AgeBenefit.EvalFormula("foo + 1", 30, 1000)).Message);
        Assert.Equal(
            "The formula did not produce a number.",
            Assert.Throws<FormulaError>(() => AgeBenefit.EvalFormula("age > 1", 30, 1000)).Message);
        Assert.Equal(
            "The formula could not be understood.",
            Assert.Throws<FormulaError>(() => AgeBenefit.EvalFormula("10**1000", 1, 1)).Message);
    }

    [Fact]
    public void FormulaGrammarAndErrorCatalogueMatchPython()
    {
        var accepted = new (string Formula, double Age, double Salary, double Expected)[]
        {
            ("1000", 40, 100, 1000),
            ("1.25", 40, 100, 1.25),
            ("1_000", 40, 100, 1000),
            ("age", 40, 100, 40),
            ("salary", 40, 100, 100),
            ("age + salary", 40, 100, 140),
            ("salary - age", 40, 100, 60),
            ("age * 2", 40, 100, 80),
            ("salary / age", 40, 100, 2.5),
            ("salary % age", 40, 100, 20),
            ("2 ** 3", 40, 100, 8),
            ("+age", 40, 100, 40),
            ("-age", 40, 100, -40),
            ("1 if not age else 0", 0, 100, 1),
            ("1 if age < 50 else 0", 40, 100, 1),
            ("1 if age <= 40 else 0", 40, 100, 1),
            ("1 if age > 30 else 0", 40, 100, 1),
            ("1 if age >= 40 else 0", 40, 100, 1),
            ("1 if age == 40 else 0", 40, 100, 1),
            ("1 if age != 30 else 0", 40, 100, 1),
            ("1 if age and salary else 0", 40, 100, 1),
            ("1 if age or 0 else 0", 0, 100, 0),
            ("age if age < 50 else salary", 40, 100, 40),
            ("if(age, 7, 9)", 40, 100, 7),
            ("min(age, salary)", 40, 100, 40),
            ("max(age, salary)", 40, 100, 100),
            ("round(2.5)", 40, 100, 2),
            ("abs(-age)", 40, 100, 40),
            ("1 if and(age, salary) else 0", 40, 100, 1),
            ("1 if or(0, age) else 0", 40, 100, 1),
            ("1 if not(0) else 0", 40, 100, 1)
        };
        foreach (var (formula, age, salary, expected) in accepted)
        {
            Assert.Equal(expected, AgeBenefit.EvalFormula(formula, age, salary));
        }

        var errors = new (string Message, string[] Formulas)[]
        {
            ("Enter a formula.", [""]),
            (
                "The formula could not be understood.",
                ["age +", "min()", "min(2)", "10**1000"]),
            ("Only numbers are allowed in a formula.", ["True"]),
            ("Unknown name 'foo'. Use age and salary.", ["foo + 1"]),
            ("Unsupported comparison in formula.", ["age in salary"]),
            ("Only simple function calls are allowed.", ["(age + 1)(2)"]),
            ("Unknown or unsupported function 'foo'.", ["foo(age)"]),
            ("Unsupported expression.", ["age.__class__"]),
            ("The formula divides by zero.", ["1/0"]),
            ("The formula did not produce a number.", ["age > 1"])
        };
        foreach (var (message, formulas) in errors)
        {
            foreach (var formula in formulas)
            {
                Assert.Equal(
                    message,
                    Assert.Throws<FormulaError>(
                        () => AgeBenefit.EvalFormula(formula, 40, 100)).Message);
            }
        }
    }

    [Fact]
    public void CalculatorFactoriesExposeSalaryNeedsAndReturnNoCoverForFormulaErrors()
    {
        var (bandCalculator, needsBandSalary) = AgeBenefit.MakeBandCalculator(
        [
            new(0, 40),
            new(41, 99, AgeBenefit.BandMultiple, 3)
        ]);
        Assert.True(needsBandSalary);
        Assert.Equal(300, bandCalculator(50, 100));

        var (flatCalculator, needsFlatSalary) = AgeBenefit.MakeBandCalculator(
            [new(0, 99)]);
        Assert.False(needsFlatSalary);
        Assert.Equal(0, flatCalculator(30, null));

        var (formulaCalculator, needsFormulaSalary) =
            AgeBenefit.MakeFormulaCalculator("1/(age-40)", null);
        Assert.False(needsFormulaSalary);
        Assert.Null(formulaCalculator(40, null));

        var (cappedCalculator, _) = AgeBenefit.MakeFormulaCalculator("salary*3", 500);
        Assert.Equal(500, cappedCalculator(40, 250));

        var (singleArgumentMin, _) = AgeBenefit.MakeFormulaCalculator("min(age)", null);
        Assert.Null(singleArgumentMin(40, null));
        var (emptyMin, _) = AgeBenefit.MakeFormulaCalculator("min()", null);
        Assert.Null(emptyMin(40, null));
    }

    [Fact]
    public void ComputeTracksMatchingRowsAndSkipsInvalidInputsAndCalculatorFailures()
    {
        var rows = new[]
        {
            new AgeBenefitMember("15/06/1980", 100000, 1000),
            new AgeBenefitMember("15/06/2010", 50000, 1000),
            new AgeBenefitMember("notadate", 100000, 1000),
            new AgeBenefitMember("15/06/1980", null, 1000),
            new AgeBenefitMember("15/06/1980", 100000, 1001),
            new AgeBenefitMember("15/06/2030", 100000, 1000),
            new AgeBenefitMember("15/06/1980", -1, 1000)
        };
        var bands = new[]
        {
            new AgeBand(0, 40, AgeBenefit.BandFlat, 100000),
            new AgeBand(41, 99, AgeBenefit.BandMultiple, 3)
        };
        var (calculator, needsSalary) = AgeBenefit.MakeBandCalculator(bands);
        var result = AgeBenefit.Compute(
            rows,
            1000,
            new DateOnly(2026, 4, 1),
            false,
            calculator,
            needsSalary);

        Assert.Equal([0, 1, 2, 3, 5, 6], result.Matched);
        Assert.Equal(300000, result.Values[0]);
        Assert.Equal(100000, result.Values[1]);
        Assert.Equal(2, result.Calculated);
        Assert.Equal(4, result.Skipped);
    }
}
