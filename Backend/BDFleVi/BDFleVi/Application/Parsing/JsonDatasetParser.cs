using System.Text.Json;
using BDFleVi.Application.Abstractions.Parsing;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Parsing;

public sealed class JsonDatasetParser : IDatasetParser
{
    private const int MaxRecords = 100_000;

    public DatasetFileFormat Format => DatasetFileFormat.Json;

    public async Task<ParsedDataset> ParseAsync(Stream content, CancellationToken cancellationToken)
    {
        using var document = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
        var array = document.RootElement.ValueKind switch
        {
            JsonValueKind.Array => document.RootElement,
            JsonValueKind.Object when document.RootElement.TryGetProperty("records", out var recordsElement) => recordsElement,
            _ => throw new InvalidOperationException("JSON dataset must be an array or an object with a records array.")
        };

        if (array.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("JSON records must be an array.");
        }

        var rows = new List<Dictionary<string, object?>>();
        var headers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var element in array.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (rows.Count >= MaxRecords)
            {
                throw new InvalidOperationException("JSON file exceeds the MVP limit of 100000 records.");
            }

            if (element.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidOperationException("JSON records must be objects.");
            }

            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                headers.Add(property.Name);
                row[property.Name] = ConvertValue(property.Value);
            }

            rows.Add(row);
        }

        var orderedHeaders = headers.Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var datasetId = string.Empty;
        var records = rows.Select(row => new DatasetRecord(datasetId, row)).ToArray();

        return new ParsedDataset(InferColumns(orderedHeaders, rows), records);
    }

    private static IReadOnlyCollection<DatasetColumn> InferColumns(
        IReadOnlyCollection<string> headers,
        IReadOnlyCollection<Dictionary<string, object?>> rows)
    {
        return headers
            .Select(header => new DatasetColumn(
                header,
                InferColumnType(rows.Select(row => row.GetValueOrDefault(header))),
                rows.Any(row => row.GetValueOrDefault(header) is null)))
            .ToArray();
    }

    private static DatasetColumnType InferColumnType(IEnumerable<object?> values)
    {
        var nonNullValues = values.Where(value => value is not null).ToArray();
        if (nonNullValues.Length == 0)
        {
            return DatasetColumnType.Unknown;
        }

        if (nonNullValues.All(value => value is double or decimal or int or long))
        {
            return DatasetColumnType.Number;
        }

        if (nonNullValues.All(value => value is bool))
        {
            return DatasetColumnType.Boolean;
        }

        if (nonNullValues.All(value => value is DateTimeOffset))
        {
            return DatasetColumnType.DateTime;
        }

        return DatasetColumnType.Text;
    }

    private static object? ConvertValue(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Number when element.TryGetDouble(out var number) => number,
            JsonValueKind.String when DateTimeOffset.TryParse(element.GetString(), out var dateTime) => dateTime,
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Undefined => null,
            _ => element.GetRawText()
        };
    }
}
