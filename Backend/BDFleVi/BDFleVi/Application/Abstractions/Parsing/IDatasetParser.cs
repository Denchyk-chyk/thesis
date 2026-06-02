using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Parsing;

public interface IDatasetParser
{
    DatasetFileFormat Format { get; }

    Task<ParsedDataset> ParseAsync(Stream content, CancellationToken cancellationToken);
}
