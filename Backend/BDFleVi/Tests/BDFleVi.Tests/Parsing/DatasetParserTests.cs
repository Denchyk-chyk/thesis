using System.Text;
using BDFleVi.Application.Parsing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Tests.Parsing;

public sealed class DatasetParserTests
{
    [Fact]
    public async Task CsvParser_InfersColumnsAndPreservesNullValues()
    {
        var csv = """
            day,value,category
            1,10,A
            2,,A
            3,30,B
            """;

        var parser = new CsvDatasetParser();

        var result = await parser.ParseAsync(ToStream(csv), CancellationToken.None);

        Assert.Equal(3, result.Records.Count);
        Assert.Contains(result.Columns, column =>
            column.Name == "value" &&
            column.Type == DatasetColumnType.Number &&
            column.HasMissingValues);
        Assert.Null(result.Records.ElementAt(1).Values["value"]);
    }

    [Fact]
    public async Task JsonParser_AcceptsObjectWithRecordsArray()
    {
        var json = """
            {
              "records": [
                { "day": 1, "value": 10, "category": "A" },
                { "day": 2, "value": null, "category": "A" }
              ]
            }
            """;

        var parser = new JsonDatasetParser();

        var result = await parser.ParseAsync(ToStream(json), CancellationToken.None);

        Assert.Equal(2, result.Records.Count);
        Assert.Contains(result.Columns, column => column.Name == "value" && column.HasMissingValues);
        Assert.Equal("A", result.Records.First().Values["category"]);
    }

    private static Stream ToStream(string value)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(value));
    }
}
