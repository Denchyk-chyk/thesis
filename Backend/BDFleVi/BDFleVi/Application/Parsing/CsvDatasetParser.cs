using System.Globalization;
using BDFleVi.Application.Abstractions.Parsing;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Parsing;

public sealed class CsvDatasetParser : IDatasetParser
{
    private const int MaxRecords = 100_000;

    public DatasetFileFormat Format => DatasetFileFormat.Csv;

    public async Task<ParsedDataset> ParseAsync(Stream content, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(content, leaveOpen: true);

        var headerLine = await reader.ReadLineAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(headerLine))
        {
            throw new InvalidOperationException("CSV file must contain a header row.");
        }

        var headers = ParseLine(headerLine).Select(header => header.Trim()).ToArray();
        if (headers.Length == 0 || headers.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException("CSV header contains empty column names.");
        }

        var rows = new List<Dictionary<string, object?>>();
        string? line;

        while ((line = await reader.ReadLineAsync(cancellationToken)) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (rows.Count >= MaxRecords)
            {
                throw new InvalidOperationException("CSV file exceeds the MVP limit of 100000 records.");
            }

            var values = ParseLine(line);
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            for (var index = 0; index < headers.Length; index++)
            {
                row[headers[index]] = index < values.Count ? ConvertValue(values[index]) : null;
            }

            rows.Add(row);
        }

        var datasetId = string.Empty;
        var records = rows
            .Select(row => new DatasetRecord(datasetId, row))
            .ToArray();

        return new ParsedDataset(InferColumns(headers, rows), records);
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

    private static object? ConvertValue(string value)
    {
        var trimmed = value.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        if (bool.TryParse(trimmed, out var boolean))
        {
            return boolean;
        }

        if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dateTime))
        {
            return dateTime;
        }

        return trimmed;
    }

    private static IReadOnlyList<string> ParseLine(string line)
    {
        var result = new List<string>();
        var current = new StringWriter(CultureInfo.InvariantCulture);
        var inQuotes = false;

        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];

            if (character == '"')
            {
                if (inQuotes && index + 1 < line.Length && line[index + 1] == '"')
                {
                    current.Write('"');
                    index++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }

                continue;
            }

            if (character == ',' && !inQuotes)
            {
                result.Add(current.ToString());
                current.GetStringBuilder().Clear();
                continue;
            }

            current.Write(character);
        }

        result.Add(current.ToString());
        return result;
    }
}
