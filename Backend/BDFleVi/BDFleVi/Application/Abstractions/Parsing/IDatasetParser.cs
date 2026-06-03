using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Parsing;

/// <summary>
/// Parses raw dataset file content into normalized in-memory records.
/// </summary>
public interface IDatasetParser
{
    /// <summary>
    /// Gets the file format supported by this parser.
    /// </summary>
    DatasetFileFormat Format { get; }

    /// <summary>
    /// Parses dataset file content.
    /// </summary>
    /// <param name="content">Readable stream containing dataset file content.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Parsed dataset columns and records.</returns>
    Task<ParsedDataset> ParseAsync(Stream content, CancellationToken cancellationToken);
}
