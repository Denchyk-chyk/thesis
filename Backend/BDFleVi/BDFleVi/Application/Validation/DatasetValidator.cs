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
    private const long MaxUploadSizeBytes = 100 * 1024 * 1024;
    private const int MaxFileNameLength = 255;
    private const int ContentSniffBytes = 512;
    private static readonly HashSet<string> CsvContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/csv",
        "application/csv",
        "application/vnd.ms-excel"
    };

    private static readonly HashSet<string> JsonContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/json",
        "text/json"
    };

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

    private static readonly HashSet<string> ChartTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "line",
        "bar",
        "scatter"
    };

    private static readonly HashSet<string> StreamingStrategies = new(StringComparer.OrdinalIgnoreCase)
    {
        Contracts.Preprocessing.StreamingStrategies.OverviewFirst,
        Contracts.Preprocessing.StreamingStrategies.Chronological
    };

    public async Task ValidateUploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.OwnerId))
        {
            throw ApiException.Validation("Dataset owner is required.");
        }

        if (string.IsNullOrWhiteSpace(request.FileName))
        {
            throw ApiException.Validation("Dataset file name is required.");
        }

        var fileName = request.FileName.Trim();
        if (fileName.Length > MaxFileNameLength)
        {
            throw ApiException.Validation("Dataset file name is too long.");
        }

        if (fileName.Contains('/') ||
            fileName.Contains('\\') ||
            !string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
        {
            throw ApiException.Validation("Dataset file name must not contain path segments.");
        }

        if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw ApiException.Validation("Dataset file name contains invalid characters.");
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

        if (!Enum.IsDefined(request.Format))
        {
            throw ApiException.Validation($"Dataset file format '{request.Format}' is not supported.");
        }

        var extension = Path.GetExtension(fileName);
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

        if (!IsAllowedContentType(request.ContentType, request.Format))
        {
            throw ApiException.Validation("Dataset content type is not allowed for the selected file format.");
        }

        await ValidateContentPrefixAsync(request.Content, request.Format, cancellationToken);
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

        if (!Enum.IsDefined(options.AggregationMethod))
        {
            throw ApiException.Validation($"Aggregation method '{options.AggregationMethod}' is not supported.");
        }

        if (!ChartTypes.Contains(options.ChartType))
        {
            throw ApiException.Validation($"Chart type '{options.ChartType}' is not supported.");
        }

        if (!StreamingStrategies.Contains(options.StreamingStrategy))
        {
            throw ApiException.Validation($"Streaming strategy '{options.StreamingStrategy}' is not supported.");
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
        var yAxisColumns = GetYAxisColumns(options);

        if (xAxisColumn.Type == DatasetColumnType.Unknown)
        {
            throw ApiException.Validation($"X-axis column '{xAxisColumn.Name}' has an unknown type.");
        }

        foreach (var yAxisColumnName in yAxisColumns)
        {
            var yAxisColumn = FindColumn(columnsByName, yAxisColumnName, "Y-axis");
            if (yAxisColumn.Type != DatasetColumnType.Number)
            {
                throw ApiException.Validation($"Y-axis column '{yAxisColumn.Name}' must be numeric.");
            }
        }

        if (!string.IsNullOrWhiteSpace(options.CategoryColumn))
        {
            var categoryColumn = FindColumn(columnsByName, options.CategoryColumn, "Category");
            if (categoryColumn.Type == DatasetColumnType.Unknown)
            {
                throw ApiException.Validation($"Category column '{categoryColumn.Name}' has an unknown type.");
            }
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

    private static IReadOnlyCollection<string> GetYAxisColumns(PreprocessingOptionsDto options)
    {
        var configuredColumns = options.YAxisColumns
            .Where(column => !string.IsNullOrWhiteSpace(column))
            .Select(column => column.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (configuredColumns.Length > 0)
        {
            return configuredColumns;
        }

        if (string.IsNullOrWhiteSpace(options.YAxisColumn))
        {
            throw ApiException.Validation("Y-axis column is required.");
        }

        return [options.YAxisColumn.Trim()];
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

    private static bool IsAllowedContentType(string contentType, DatasetFileFormat format)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return false;
        }

        var normalized = contentType.Split(';', 2)[0].Trim();
        return format switch
        {
            DatasetFileFormat.Csv => CsvContentTypes.Contains(normalized),
            DatasetFileFormat.Json => JsonContentTypes.Contains(normalized) ||
                                      normalized.EndsWith("+json", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static async Task ValidateContentPrefixAsync(
        Stream content,
        DatasetFileFormat format,
        CancellationToken cancellationToken)
    {
        if (!content.CanSeek)
        {
            return;
        }

        var originalPosition = content.Position;
        var buffer = new byte[ContentSniffBytes];

        try
        {
            content.Position = 0;
            var bytesRead = await content.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
            var firstByte = FindFirstMeaningfulByte(buffer.AsSpan(0, bytesRead));

            if (format == DatasetFileFormat.Json &&
                firstByte != (byte)'{' &&
                firstByte != (byte)'[')
            {
                throw ApiException.Validation("JSON uploads must start with an object or array.");
            }

            if (format == DatasetFileFormat.Csv &&
                (firstByte == (byte)'{' || firstByte == (byte)'['))
            {
                throw ApiException.Validation("CSV uploads must not contain JSON content.");
            }
        }
        finally
        {
            content.Position = originalPosition;
        }
    }

    private static byte? FindFirstMeaningfulByte(ReadOnlySpan<byte> bytes)
    {
        var index = HasUtf8ByteOrderMark(bytes) ? 3 : 0;
        for (; index < bytes.Length; index++)
        {
            var value = bytes[index];
            if (value is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            {
                continue;
            }

            return value;
        }

        return null;
    }

    private static bool HasUtf8ByteOrderMark(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
    }
}
