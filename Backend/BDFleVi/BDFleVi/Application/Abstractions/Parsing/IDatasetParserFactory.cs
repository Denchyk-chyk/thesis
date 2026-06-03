using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Parsing;

/// <summary>
/// Creates dataset parsers for supported input formats.
/// </summary>
public interface IDatasetParserFactory
{
    /// <summary>
    /// Creates a parser for the requested dataset file format.
    /// </summary>
    /// <param name="format">Dataset file format.</param>
    /// <returns>Parser that supports the requested format.</returns>
    IDatasetParser Create(DatasetFileFormat format);
}
