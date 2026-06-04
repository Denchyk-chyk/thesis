using System.Globalization;
using System.Runtime.CompilerServices;
using BDFleVi.Application.Abstractions.Parsing;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Parsing;

public sealed class CsvDatasetParser : IDatasetParser
{
    public DatasetFileFormat Format => DatasetFileFormat.Csv;

    public async Task<ParsedDatasetInspection> InspectAsync(Stream content, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(content, leaveOpen: true);
        var headers = await ReadHeadersAsync(reader, cancellationToken);
        var states = headers.ToDictionary(
            header => header,
            _ => new ColumnInferenceState(),
            StringComparer.OrdinalIgnoreCase);

        var recordCount = 0;
        string? line;

        while ((line = await reader.ReadLineAsync(cancellationToken)) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var values = ParseLine(line);
            ObserveRow(headers, values, states);
            recordCount++;
        }

        var columns = headers
            .Select(header => new DatasetColumn(header, states[header].GetColumnType(), states[header].HasMissingValues))
            .ToArray();

        return new ParsedDatasetInspection(columns, recordCount);
    }

    public async IAsyncEnumerable<DatasetRecord> ReadRecordsAsync(
        string datasetId,
        Stream content,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(content, leaveOpen: true);
        var headers = await ReadHeadersAsync(reader, cancellationToken);
        string? line;

        while ((line = await reader.ReadLineAsync(cancellationToken)) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var values = ParseLine(line);
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            for (var index = 0; index < headers.Length; index++)
            {
                row[headers[index]] = index < values.Count ? ConvertValue(values[index]) : null;
            }

            yield return new DatasetRecord(datasetId, row);
        }
    }

    public async Task<ParsedDataset> ParseAsync(Stream content, CancellationToken cancellationToken)
    {
        EnsureSeekable(content);

        var inspection = await InspectAsync(content, cancellationToken);
        content.Position = 0;

        var records = new List<DatasetRecord>();
        await foreach (var record in ReadRecordsAsync(string.Empty, content, cancellationToken))
        {
            records.Add(record);
        }

        return new ParsedDataset(inspection.Columns, records);
    }

    private static async Task<string[]> ReadHeadersAsync(
        StreamReader reader,
        CancellationToken cancellationToken)
    {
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

        if (headers.Length != headers.Distinct(StringComparer.OrdinalIgnoreCase).Count())
        {
            throw new InvalidOperationException("CSV header contains duplicate column names.");
        }

        return headers;
    }

    private static void ObserveRow(
        IReadOnlyList<string> headers,
        IReadOnlyList<string> values,
        IReadOnlyDictionary<string, ColumnInferenceState> states)
    {
        for (var index = 0; index < headers.Count; index++)
        {
            var value = index < values.Count ? ConvertValue(values[index]) : null;
            states[headers[index]].Observe(value);
        }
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

    private static void EnsureSeekable(Stream content)
    {
        if (!content.CanSeek)
        {
            throw new InvalidOperationException("In-memory parsing requires a seekable stream.");
        }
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

    private sealed class ColumnInferenceState
    {
        private bool hasNonNullValue;
        private bool allNumbers = true;
        private bool allBooleans = true;
        private bool allDateTimes = true;

        public bool HasMissingValues { get; private set; }

        public void Observe(object? value)
        {
            if (value is null)
            {
                HasMissingValues = true;
                return;
            }

            hasNonNullValue = true;
            allNumbers &= value is double or decimal or int or long;
            allBooleans &= value is bool;
            allDateTimes &= value is DateTimeOffset;
        }

        public DatasetColumnType GetColumnType()
        {
            if (!hasNonNullValue)
            {
                return DatasetColumnType.Unknown;
            }

            if (allNumbers)
            {
                return DatasetColumnType.Number;
            }

            if (allBooleans)
            {
                return DatasetColumnType.Boolean;
            }

            if (allDateTimes)
            {
                return DatasetColumnType.DateTime;
            }

            return DatasetColumnType.Text;
        }
    }
}
