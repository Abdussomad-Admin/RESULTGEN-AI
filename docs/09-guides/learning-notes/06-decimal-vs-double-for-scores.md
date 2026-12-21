# Learning note 06: decimal, not double, for scores

## The problem with double
`double` (and `float`) store numbers in **base 2**. Most base-10 fractions have no exact base-2 form,
in the same way 1/3 has no exact decimal form. So:

```csharp
0.1 + 0.2 == 0.3          // false with double: 0.30000000000000004
0.1m + 0.2m == 0.3m       // true with decimal
```

For a results system this matters. If a total of `69.99999999` is shown as 70 but graded as 69.99, the
student gets a B on a report card that says 70. Grade boundaries (rule R2) are exact comparisons
(`total >= 70`), so the numbers must be exact too.

## What ResultGen does
- **C#:** every score, maximum, total and average is `decimal` (base 10, 28 to 29 significant digits).
  `ResultCalculator` never touches `double`. The unit test
  `Decimal_arithmetic_has_no_floating_point_drift` pins this.
- **PostgreSQL:** the columns are `numeric(5,2)`: up to 999.99, exactly two decimal places. EF Core maps
  `decimal` to `numeric` once you give a precision: `b.Property(x => x.Score).HasPrecision(5, 2)`.
- **Rounding:** `Math.Round(value, 2, MidpointRounding.AwayFromZero)`. .NET's default is *banker's
  rounding* (`ToEven`: 70.005 becomes 70.00), which surprises teachers. Away from zero gives 70.01, like
  rounding on paper.
- **Validation:** a score must have at most 2 decimal places (`decimal.Round(score, 2) == score`), so
  the database never has to round silently.

## Where double is still fine
Things that are not money or marks: chart sizes, the seed's random "ability" numbers. The seed turns them
into half marks with `decimal` before saving.

## In JavaScript
JavaScript only has binary `number`. The browser **displays** scores (formatting `12.5` without trailing
zeros) and runs **the same checks** as the API for instant feedback, but every number that counts is
calculated on the server in C#.
