using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Validation;

public sealed class DatasetValidator : IDatasetValidator
{
    private const long MaxUploadSizeBytes = 25 * 1024 * 1024;
    private static readonly HashSet<string> EqualityOperators = new(StringComparer.OrdinalIgnoreCase)
    {
        "eq",
        "=",
        "==",
        "ne",
        "!="
    };

    private static readonly HashSet<string> NumericOperators = new(StringComparer.OrdinalIgnoreCase)
    {
        "gt",
        ">",
        "gte",
        ">=",
        "lt",
        "<",
        "lte",
        "<="
    };

    public Task ValidateUploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.OwnerId))
        {
            throw ApiException.Validation("Dataset owner is required.");
        }

        if (string.IsNullOrWhiteSpace(request.FileName))
        {
            throw ApiException.Validation("Dataset file name is required.");
        }

        if (request.Content is null || !request.Content.CanRead)
        {
            throw ApiException.Validation("Dataset content must be readable.");
        }

        if (request.ContentLength > MaxUploadSizeBytes ||
            request.Content.CanSeek && request.Content.Length > MaxUploadSizeBytes)
        {
            throw ApiException.Validation("Dataset file is too large for the MVP upload limit.");
        }

        var extension = Path.GetExtension(request.FileName);
        if (request.Format == DatasetFileFormat.Csv &&
            !string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
        {
            throw ApiException.Validation("CSV uploads must use the .csv file extension.");
        }

        if (request.Format == DatasetFileFormat.Json &&
            !string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase))
        {
            throw ApiException.Validation("JSON uploads must use the .json file extension.");
        }

        if (!Enum.IsDefined(request.Format))
        {
            throw ApiException.Validation($"Dataset file format '{request.Format}' is not supported.");
        }

        return Task.CompletedTask;
    }

    public Task ValidatePreprocessingAsync(
        PreprocessingOptionsDto options,
        IReadOnlyCollection<DatasetColumn> columns,
        CancellationToken cancellationToken)
    {
        if (options is null)
        {
            throw ApiException.Validation("Preprocessing options are required.");
        }

        if (!Enum.IsDefined(options.NullHandlingMode))
        {
            throw ApiException.Validation($"Null handling mode '{options.NullHandlingMode}' is not supported.");
        }

        if (!Enum.IsDefined(options.NormalizationMode))
        {
            throw ApiException.Validation($"Normalization mode '{options.NormalizationMode}' is not supported.");
        }

        if (options.BinSize <= 0)
        {
            throw ApiException.Validation("Aggregation bin size must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(options.XAxisColumn))
        {
            throw ApiException.Validation("X-axis column is required.");
        }

        if (string.IsNullOrWhiteSpace(options.YAxisColumn))
        {
            throw ApiException.Validation("Y-axis column is required.");
        }

        if (columns is null || columns.Count == 0)
        {
            throw ApiException.Validation("Dataset must contain at least one column.");
        }

        var columnsByName = BuildColumnLookup(columns);

        var xAxisColumn = FindColumn(columnsByName, options.XAxisColumn, "X-axis");
        var yAxisColumn = FindColumn(columnsByName, options.YAxisColumn, "Y-axis");

        if (xAxisColumn.Type == DatasetColumnType.Unknown)
        {
            throw ApiException.Validation($"X-axis column '{xAxisColumn.Name}' has an unknown type.");
        }

        if (yAxisColumn.Type != DatasetColumnType.Number)
        {
            throw ApiException.Validation($"Y-axis column '{yAxisColumn.Name}' must be numeric.");
        }

        var filters = options.Filters ?? throw ApiException.Validation("Filters collection is required.");
        foreach (var filter in filters)
        {
            if (filter is null)
            {
                throw ApiException.Validation("Filter rule is required.");
            }

            ValidateFilter(filter, columnsByName);
        }

        return Task.CompletedTask;
    }

    private static IReadOnlyDictionary<string, DatasetColumn> BuildColumnLookup(IReadOnlyCollection<DatasetColumn> columns)
    {
        var columnsByName = new Dictionary<string, DatasetColumn>(StringComparer.OrdinalIgnoreCase);

        foreach (var column in columns)
        {
            if (string.IsNullOrWhiteSpace(column.Name))
            {
                throw ApiException.Validation("Dataset contains a column without a name.");
            }

            if (!columnsByName.TryAdd(column.Name.Trim(), column))
            {
                throw ApiException.Validation($"Dataset contains duplicate column '{column.Name}'.");
            }
        }

        return columnsByName;
    }

    private static DatasetColumn FindColumn(
        IReadOnlyDictionary<string, DatasetColumn> columnsByName,
        string columnName,
        string role)
    {
        if (columnsByName.TryGetValue(columnName.Trim(), out var column))
        {
            return column;
        }

        throw ApiException.Validation($"{role} column '{columnName}' does not exist in the dataset.");
    }

    private static void ValidateFilter(
        FilterRuleDto filter,
        IReadOnlyDictionary<string, DatasetColumn> columnsByName)
    {
        if (string.IsNullOrWhiteSpace(filter.Column))
        {
            throw ApiException.Validation("Filter column is required.");
        }

        if (string.IsNullOrWhiteSpace(filter.Operator))
        {
            throw ApiException.Validation($"Filter operator for column '{filter.Column}' is required.");
        }

        if (string.IsNullOrWhiteSpace(filter.Value))
        {
            throw ApiException.Validation($"Filter value for column '{filter.Column}' is required.");
        }

        var column = FindColumn(columnsByName, filter.Column, "Filter");
        var operation = filter.Operator.Trim();

        if (EqualityOperators.Contains(operation))
        {
            return;
        }

        if (NumericOperators.Contains(operation))
        {
            if (column.Type != DatasetColumnType.Number)
            {
                throw ApiException.Validation(
                    $"Filter operator '{operation}' requires numeric column '{column.Name}'.");
            }

            if (!DatasetValue.TryGetNumber(filter.Value, out _))
            {
                throw ApiException.Validation(
                    $"Filter value for numeric column '{column.Name}' must be a number.");
            }

            return;
        }

        if (string.Equals(operation, "contains", StringComparison.OrdinalIgnoreCase))
        {
            if (column.Type != DatasetColumnType.Text)
            {
                throw ApiException.Validation(
                    $"Filter operator 'contains' requires text column '{column.Name}'.");
            }

            return;
        }

        throw ApiException.Validation($"Filter operator '{operation}' is not supported.");
    }
}
