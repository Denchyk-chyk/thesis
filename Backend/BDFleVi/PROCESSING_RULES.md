# Processing Rules

This document defines the deterministic preprocessing and aggregation rules used before a dataset is streamed to the visualization API.

## Pipeline Order

Every visualization job applies processing in this order:

1. Filtering
2. Null handling
3. Normalization
4. Binned aggregation

Each step returns a new record collection and must preserve the original record order unless the rule explicitly removes records.

## Numeric Values

A value is considered numeric when it is one of these values:

- `double`
- `float`
- `decimal`
- `int`
- `long`
- string parseable as an invariant-culture floating-point number

Missing values, invalid numeric strings, booleans, objects, arrays, and empty non-numeric text are not numeric.

## Filtering

Filters are combined with logical `AND`.

If a filtered column is missing, the record does not match the filter.

Numeric comparisons are used only when both the record value and the expected filter value are numeric. Supported numeric operators:

- `eq`, `=`, `==`
- `ne`, `!=`
- `gt`, `>`
- `gte`, `>=`
- `lt`, `<`
- `lte`, `<=`

Text comparisons are case-insensitive. Supported text operators:

- `eq`, `=`, `==`
- `ne`, `!=`
- `contains`

Unknown operators are treated as a pass-through rule for backward compatibility.

## Null Handling

### Drop Records

`Drop` removes any record that contains at least one missing column value in the record payload.

A missing value is any `null` value. Invalid numeric strings are not removed by this rule unless they are also `null`.

### Fill With Mean

`FillWithMean` replaces missing values in numeric columns with the arithmetic mean of that column.

Formula:

```text
mean = sum(valid numeric values) / count(valid numeric values)
```

Rules:

- Only valid numeric values participate in the mean.
- Only `null` or missing values are replaced.
- Columns without at least one valid numeric value are left unchanged.
- Non-null non-numeric values are left unchanged.

### Linear Interpolation

`Interpolate` replaces missing numeric values between two known numeric neighbors using linear interpolation over record positions.

Formula:

```text
y = y1 + ((i - i1) * (y2 - y1) / (i2 - i1))
```

Where:

- `i` is the current record index.
- `i1` and `i2` are the previous and next known numeric record indexes.
- `y1` and `y2` are the previous and next known numeric values.

Rules:

- Only gaps bounded by numeric values on both sides are interpolated.
- Leading gaps remain unchanged.
- Trailing gaps remain unchanged.
- Non-null non-numeric values are left unchanged.
- A missing column is treated like a `null` value for interpolation, but only if the column exists elsewhere in the dataset.

## Normalization

Normalization is applied only to selected numeric columns.

### None

`None` returns records unchanged.

### Min-Max

`MinMax` maps numeric values to the `[0, 1]` range.

Formula:

```text
x' = (x - min) / (max - min)
```

Rules:

- `min` and `max` are calculated from valid numeric values only.
- Non-numeric values are left unchanged.
- If a column has no valid numeric values, it is left unchanged.
- If `max == min`, every valid numeric value in that column becomes `0`.

### Z-Score

`ZScore` maps numeric values to population standard-score values.

Formulas:

```text
mean = sum(values) / count(values)
variance = sum((x - mean)^2) / count(values)
standardDeviation = sqrt(variance)
z = (x - mean) / standardDeviation
```

Rules:

- Population standard deviation is used, not sample standard deviation.
- Only valid numeric values participate in the statistics.
- Non-numeric values are left unchanged.
- If a column has no valid numeric values, it is left unchanged.
- If `standardDeviation == 0`, every valid numeric value in that column becomes `0`.

## Binned Aggregation

Binned aggregation reduces the number of streamed points for browser-friendly rendering.

Formula:

```text
binIndex = recordIndex / binSize
binValues = valid numeric y values in bin
```

Rules:

- `binSize` is clamped to at least `1`.
- Bins are fixed-size groups based on record order.
- The x-axis value of a bin is the first record's x-axis value.
- If the first record has no x-axis value, the x-axis value is `Bin N`, where `N` starts at `1`.
- Only valid numeric y values participate in numeric aggregation.
- Multiple selected y-axis columns produce multiple streamed series.
- If `categoryColumn` is set, each category value creates a separate series for each selected metric.

Supported aggregation methods:

```text
Average = sum(binValues) / count(binValues)
Sum = sum(binValues)
Min = min(binValues)
Max = max(binValues)
Count = count(binValues)
Median = middle(sorted(binValues))
```

Median rules:

- Odd value count returns the middle sorted value.
- Even value count returns the average of the two central sorted values.

Empty-bin rules:

- `Count` returns `0` when a bin has no valid numeric values.
- Other aggregation methods return `null` when a bin has no valid numeric values.
