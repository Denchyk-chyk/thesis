using BDFleVi.Application.Abstractions.Parsing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Parsing;

public sealed class DatasetParserFactory : IDatasetParserFactory
{
    private readonly IReadOnlyDictionary<DatasetFileFormat, IDatasetParser> parsers;

    public DatasetParserFactory(IEnumerable<IDatasetParser> parsers)
    {
        this.parsers = parsers.ToDictionary(parser => parser.Format);
    }

    public IDatasetParser Create(DatasetFileFormat format)
    {
        if (parsers.TryGetValue(format, out var parser))
        {
            return parser;
        }

        throw new NotSupportedException($"Dataset format '{format}' is not supported.");
    }
}
