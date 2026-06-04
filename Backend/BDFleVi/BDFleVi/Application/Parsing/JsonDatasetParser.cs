using System.Runtime.CompilerServices;
using System.Text.Json;
using BDFleVi.Application.Abstractions.Parsing;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Parsing;

public sealed class JsonDatasetParser : IDatasetParser
{
    public DatasetFileFormat Format => DatasetFileFormat.Json;

    public async Task<ParsedDatasetInspection> InspectAsync(Stream content, CancellationToken cancellationToken)
    {
        var shape = await DetectShapeAsync(content, cancellationToken);

        return shape switch
        {
            JsonDatasetShape.Array => await InspectArrayAsync(content, cancellationToken),
            JsonDatasetShape.RecordsObject => await InspectRecordsObjectAsync(content, cancellationToken),
            _ => throw new InvalidOperationException("JSON dataset must be an array or an object with a records array.")
        };
    }

    public async IAsyncEnumerable<DatasetRecord> ReadRecordsAsync(
        string datasetId,
        Stream content,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var shape = await DetectShapeAsync(content, cancellationToken);

        if (shape == JsonDatasetShape.Array)
        {
            await foreach (var record in ReadArrayRecordsAsync(datasetId, content, cancellationToken))
            {
                yield return record;
            }

            yield break;
        }

        if (shape == JsonDatasetShape.RecordsObject)
        {
            await foreach (var record in ReadRecordsObjectAsync(datasetId, content, cancellationToken))
            {
                yield return record;
            }

            yield break;
        }

        throw new InvalidOperationException("JSON dataset must be an array or an object with a records array.");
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

    private static async Task<ParsedDatasetInspection> InspectArrayAsync(
        Stream content,
        CancellationToken cancellationToken)
    {
        var states = new Dictionary<string, ColumnInferenceState>(StringComparer.OrdinalIgnoreCase);
        var recordCount = 0;

        await foreach (var element in JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(
            content,
            cancellationToken: cancellationToken))
        {
            ObserveRecord(element, states, recordCount);
            recordCount++;
        }

        return BuildInspection(states, recordCount);
    }

    private static async Task<ParsedDatasetInspection> InspectRecordsObjectAsync(
        Stream content,
        CancellationToken cancellationToken)
    {
        using var document = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
        var array = GetRecordsArray(document.RootElement);

        var states = new Dictionary<string, ColumnInferenceState>(StringComparer.OrdinalIgnoreCase);
        var recordCount = 0;

        foreach (var element in array.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            ObserveRecord(element, states, recordCount);
            recordCount++;
        }

        return BuildInspection(states, recordCount);
    }

    private static async IAsyncEnumerable<DatasetRecord> ReadArrayRecordsAsync(
        string datasetId,
        Stream content,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var element in JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(
            content,
            cancellationToken: cancellationToken))
        {
            yield return new DatasetRecord(datasetId, ToRow(element));
        }
    }

    private static async IAsyncEnumerable<DatasetRecord> ReadRecordsObjectAsync(
        string datasetId,
        Stream content,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var document = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
        var array = GetRecordsArray(document.RootElement);

        foreach (var element in array.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new DatasetRecord(datasetId, ToRow(element));
        }
    }

    private static void ObserveRecord(
        JsonElement element,
        IDictionary<string, ColumnInferenceState> states,
        int previousRecordCount)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("JSON records must be objects.");
        }

        var seenColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var property in element.EnumerateObject())
        {
            if (!states.TryGetValue(property.Name, out var state))
            {
                state = new ColumnInferenceState(previousRecordCount > 0);
                states[property.Name] = state;
            }

            state.Observe(ConvertValue(property.Value));
            seenColumns.Add(property.Name);
        }

        foreach (var state in states.Where(state => !seenColumns.Contains(state.Key)))
        {
            state.Value.Observe(null);
        }
    }

    private static Dictionary<string, object?> ToRow(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("JSON records must be objects.");
        }

        var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in element.EnumerateObject())
        {
            row[property.Name] = ConvertValue(property.Value);
        }

        return row;
    }

    private static ParsedDatasetInspection BuildInspection(
        IReadOnlyDictionary<string, ColumnInferenceState> states,
        int recordCount)
    {
        var columns = states
            .OrderBy(state => state.Key, StringComparer.OrdinalIgnoreCase)
            .Select(state => new DatasetColumn(
                state.Key,
                state.Value.GetColumnType(),
                state.Value.HasMissingValues))
            .ToArray();

        return new ParsedDatasetInspection(columns, recordCount);
    }

    private static JsonElement GetRecordsArray(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("records", out var array) ||
            array.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("JSON dataset must be an array or an object with a records array.");
        }

        return array;
    }

    private static async Task<JsonDatasetShape> DetectShapeAsync(
        Stream content,
        CancellationToken cancellationToken)
    {
        EnsureSeekable(content);

        var originalPosition = content.Position;
        var buffer = new byte[1];

        try
        {
            while (await content.ReadAsync(buffer, cancellationToken) == 1)
            {
                var character = (char)buffer[0];
                if (char.IsWhiteSpace(character))
                {
                    continue;
                }

                return character switch
                {
                    '[' => JsonDatasetShape.Array,
                    '{' => JsonDatasetShape.RecordsObject,
                    _ => JsonDatasetShape.Unknown
                };
            }

            return JsonDatasetShape.Unknown;
        }
        finally
        {
            content.Position = originalPosition;
        }
    }

    private static void EnsureSeekable(Stream content)
    {
        if (!content.CanSeek)
        {
            throw new InvalidOperationException("JSON streaming requires a seekable stream.");
        }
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

    private enum JsonDatasetShape
    {
        Unknown = 0,
        Array = 1,
        RecordsObject = 2
    }

    private sealed class ColumnInferenceState
    {
        private bool hasNonNullValue;
        private bool allNumbers = true;
        private bool allBooleans = true;
        private bool allDateTimes = true;

        public ColumnInferenceState(bool hasMissingValues = false)
        {
            HasMissingValues = hasMissingValues;
        }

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
