using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Parsing;

public interface IDatasetParserFactory
{
    IDatasetParser Create(DatasetFileFormat format);
}
