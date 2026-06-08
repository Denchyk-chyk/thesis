using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Validation;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;
using System.Text;

namespace BDFleVi.Tests.Validation;

public sealed class DatasetValidatorTests
{
    private readonly DatasetValidator validator = new();

    [Fact]
    public async Task ValidateUploadAsync_AcceptsSupportedCsvUpload()
    {
        var request = new DatasetUploadRequest(
            "user-1",
            "sample.csv",
            "text/csv",
            DatasetFileFormat.Csv,
            new MemoryStream([1, 2, 3]));

        await validator.ValidateUploadAsync(request, CancellationToken.None);
    }

    [Fact]
    public async Task ValidateUploadAsync_RejectsMissingOwner()
    {
        var request = new DatasetUploadRequest(
            "",
            "sample.csv",
            "text/csv",
            DatasetFileFormat.Csv,
            new MemoryStream([1]));

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidateUploadAsync(request, CancellationToken.None));

        AssertValidation(exception, "Dataset owner is required.");
    }

    [Fact]
    public async Task ValidateUploadAsync_RejectsUnreadableContent()
    {
        var request = new DatasetUploadRequest(
            "user-1",
            "sample.csv",
            "text/csv",
            DatasetFileFormat.Csv,
            new UnreadableStream());

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidateUploadAsync(request, CancellationToken.None));

        AssertValidation(exception, "Dataset content must be readable.");
    }

    [Fact]
    public async Task ValidateUploadAsync_RejectsOversizedSeekableContent()
    {
        var request = new DatasetUploadRequest(
            "user-1",
            "sample.csv",
            "text/csv",
            DatasetFileFormat.Csv,
            new SizedReadableStream(101 * 1024 * 1024));

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidateUploadAsync(request, CancellationToken.None));

        AssertValidation(exception, "Dataset file is too large for the MVP upload limit.");
    }

    [Fact]
    public async Task ValidateUploadAsync_RejectsOversizedNonSeekableContentWhenLengthIsKnown()
    {
        var request = new DatasetUploadRequest(
            "user-1",
            "sample.csv",
            "text/csv",
            DatasetFileFormat.Csv,
            new NonSeekableStream(),
            ContentLength: 101 * 1024 * 1024);

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidateUploadAsync(request, CancellationToken.None));

        AssertValidation(exception, "Dataset file is too large for the MVP upload limit.");
    }


    [Fact]
    public async Task ValidateUploadAsync_RejectsMismatchedFormatExtension()
    {
        var request = new DatasetUploadRequest(
            "user-1",
            "sample.json",
            "application/json",
            DatasetFileFormat.Csv,
            new MemoryStream([1]));

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidateUploadAsync(request, CancellationToken.None));

        AssertValidation(exception, "CSV uploads must use the .csv file extension.");
    }

    [Fact]
    public async Task ValidateUploadAsync_RejectsFileNameWithPathSegments()
    {
        var request = new DatasetUploadRequest(
            "user-1",
            "folder/sample.csv",
            "text/csv",
            DatasetFileFormat.Csv,
            new MemoryStream([1]));

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidateUploadAsync(request, CancellationToken.None));

        AssertValidation(exception, "Dataset file name must not contain path segments.");
    }

    [Fact]
    public async Task ValidateUploadAsync_RejectsMismatchedContentType()
    {
        var request = new DatasetUploadRequest(
            "user-1",
            "sample.csv",
            "application/json",
            DatasetFileFormat.Csv,
            new MemoryStream([1]));

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidateUploadAsync(request, CancellationToken.None));

        AssertValidation(exception, "Dataset content type is not allowed for the selected file format.");
    }

    [Fact]
    public async Task ValidateUploadAsync_RejectsJsonPayloadForCsvUpload()
    {
        var request = new DatasetUploadRequest(
            "user-1",
            "sample.csv",
            "text/csv",
            DatasetFileFormat.Csv,
            TextStream("{\"value\":1}"));

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidateUploadAsync(request, CancellationToken.None));

        AssertValidation(exception, "CSV uploads must not contain JSON content.");
    }

    [Fact]
    public async Task ValidateUploadAsync_AcceptsSupportedJsonUpload()
    {
        var request = new DatasetUploadRequest(
            "user-1",
            "sample.json",
            "application/json; charset=utf-8",
            DatasetFileFormat.Json,
            TextStream(" [{\"value\":1}]"));

        await validator.ValidateUploadAsync(request, CancellationToken.None);
    }

    [Fact]
    public async Task ValidateUploadAsync_RejectsNonJsonPayloadForJsonUpload()
    {
        var request = new DatasetUploadRequest(
            "user-1",
            "sample.json",
            "application/json",
            DatasetFileFormat.Json,
            TextStream("value,amount"));

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidateUploadAsync(request, CancellationToken.None));

        AssertValidation(exception, "JSON uploads must start with an object or array.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_AcceptsValidOptions()
    {
        await validator.ValidatePreprocessingAsync(ValidOptions(), Columns(), CancellationToken.None);
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsInvalidEnumValues()
    {
        var options = ValidOptions() with
        {
            NullHandlingMode = (NullHandlingMode)999
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Null handling mode '999' is not supported.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_AcceptsMultipleNumericYAxisColumnsAndCategory()
    {
        var options = ValidOptions() with
        {
            YAxisColumns = ["value", "cost"],
            CategoryColumn = "category",
            AggregationMethod = AggregationMethod.Median,
            ChartType = "scatter"
        };

        await validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None);
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsUnsupportedAggregationMethod()
    {
        var options = ValidOptions() with
        {
            AggregationMethod = (AggregationMethod)999
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Aggregation method '999' is not supported.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsUnsupportedChartType()
    {
        var options = ValidOptions() with
        {
            ChartType = "pie"
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Chart type 'pie' is not supported.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsUnsupportedStreamingStrategy()
    {
        var options = ValidOptions() with
        {
            StreamingStrategy = "RandomWalk"
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Streaming strategy 'RandomWalk' is not supported.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ValidatePreprocessingAsync_RejectsNonPositiveBinSize(int binSize)
    {
        var options = ValidOptions() with
        {
            BinSize = binSize
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Aggregation bin size must be greater than zero.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsMissingAxisColumn()
    {
        var options = ValidOptions() with
        {
            XAxisColumn = "missing"
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "X-axis column 'missing' does not exist in the dataset.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsTextYAxisColumn()
    {
        var options = ValidOptions() with
        {
            YAxisColumn = "category"
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Y-axis column 'category' must be numeric.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsTextColumnInsideMultipleYAxisColumns()
    {
        var options = ValidOptions() with
        {
            YAxisColumns = ["value", "category"]
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Y-axis column 'category' must be numeric.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsUnknownCategoryColumn()
    {
        var options = ValidOptions() with
        {
            CategoryColumn = "missing"
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Category column 'missing' does not exist in the dataset.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsDuplicateColumns()
    {
        var columns = new[]
        {
            new DatasetColumn("value", DatasetColumnType.Number, false),
            new DatasetColumn("VALUE", DatasetColumnType.Number, false)
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(ValidOptions(), columns, CancellationToken.None));

        AssertValidation(exception, "Dataset contains duplicate column 'VALUE'.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsUnknownFilterColumn()
    {
        var options = ValidOptions() with
        {
            Filters = [new FilterRuleDto("missing", "eq", "A")]
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Filter column 'missing' does not exist in the dataset.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsNullFilterRule()
    {
        var options = ValidOptions() with
        {
            Filters = [null!]
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Filter rule is required.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsUnsupportedFilterOperator()
    {
        var options = ValidOptions() with
        {
            Filters = [new FilterRuleDto("category", "startsWith", "A")]
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Filter operator 'startsWith' is not supported.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsNumericOperatorForTextColumn()
    {
        var options = ValidOptions() with
        {
            Filters = [new FilterRuleDto("category", "gt", "A")]
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Filter operator 'gt' requires numeric column 'category'.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsNonNumericFilterValueForNumericComparison()
    {
        var options = ValidOptions() with
        {
            Filters = [new FilterRuleDto("value", "gt", "large")]
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Filter value for numeric column 'value' must be a number.");
    }

    [Fact]
    public async Task ValidatePreprocessingAsync_RejectsContainsForNumericColumn()
    {
        var options = ValidOptions() with
        {
            Filters = [new FilterRuleDto("value", "contains", "1")]
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            validator.ValidatePreprocessingAsync(options, Columns(), CancellationToken.None));

        AssertValidation(exception, "Filter operator 'contains' requires text column 'value'.");
    }

    private static PreprocessingOptionsDto ValidOptions()
    {
        return new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 1,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: []);
    }

    private static IReadOnlyCollection<DatasetColumn> Columns()
    {
        return
        [
            new DatasetColumn("day", DatasetColumnType.Number, false),
            new DatasetColumn("value", DatasetColumnType.Number, false),
            new DatasetColumn("cost", DatasetColumnType.Number, false),
            new DatasetColumn("category", DatasetColumnType.Text, false)
        ];
    }

    private static void AssertValidation(ApiException exception, string message)
    {
        Assert.Equal(ApiErrorCode.ValidationFailed, exception.Code);
        Assert.Equal(400, exception.StatusCode);
        Assert.Equal(message, exception.Message);
    }

    private static MemoryStream TextStream(string value)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(value));
    }

    private sealed class UnreadableStream : MemoryStream
    {
        public override bool CanRead => false;
    }

    private sealed class SizedReadableStream : Stream
    {
        private readonly long length;

        public SizedReadableStream(long length)
        {
            this.length = length;
        }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position { get; set; }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return 0;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            Position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => Position + offset,
                SeekOrigin.End => Length + offset,
                _ => Position
            };

            return Position;
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class NonSeekableStream : MemoryStream
    {
        public override bool CanSeek => false;
    }
}
