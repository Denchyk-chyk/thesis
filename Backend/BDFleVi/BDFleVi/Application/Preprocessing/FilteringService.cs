using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Preprocessing;

public sealed class FilteringService : IFilteringService
{
    public Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<FilterRuleDto> filters,
        CancellationToken cancellationToken)
    {
        if (filters.Count == 0)
        {
            return Task.FromResult(records);
        }

        var filtered = records.Where(record => filters.All(filter => Matches(record, filter))).ToArray();
        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(filtered);
    }

    private static bool Matches(DatasetRecord record, FilterRuleDto filter)
    {
        if (!record.Values.TryGetValue(filter.Column, out var currentValue))
        {
            return false;
        }

        var currentText = currentValue?.ToString() ?? string.Empty;
        var expected = filter.Value ?? string.Empty;
        var operation = filter.Operator.Trim().ToLowerInvariant();

        if (DatasetValue.TryGetNumber(currentValue, out var currentNumber) &&
            DatasetValue.TryGetNumber(expected, out var expectedNumber))
        {
            return operation switch
            {
                "eq" or "=" or "==" => currentNumber.Equals(expectedNumber),
                "ne" or "!=" => !currentNumber.Equals(expectedNumber),
                "gt" or ">" => currentNumber > expectedNumber,
                "gte" or ">=" => currentNumber >= expectedNumber,
                "lt" or "<" => currentNumber < expectedNumber,
                "lte" or "<=" => currentNumber <= expectedNumber,
                _ => true
            };
        }

        return operation switch
        {
            "eq" or "=" or "==" => string.Equals(currentText, expected, StringComparison.OrdinalIgnoreCase),
            "ne" or "!=" => !string.Equals(currentText, expected, StringComparison.OrdinalIgnoreCase),
            "contains" => currentText.Contains(expected, StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }
}
