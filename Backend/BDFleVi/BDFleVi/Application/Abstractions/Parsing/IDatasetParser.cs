using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Parsing;

/// <summary>
/// Parses raw dataset file content into schema metadata and streamed records.
/// </summary>
public interface IDatasetParser
{
    /// <summary>
    /// Gets the file format supported by this parser.
    /// </summary>
    DatasetFileFormat Format { get; }

    /// <summary>
    /// Inspects dataset file content and infers schema without materializing every record.
    /// </summary>
    /// <param name="content">Readable stream containing dataset file content.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Inferred dataset columns and total record count.</returns>
    Task<ParsedDatasetInspection> InspectAsync(Stream content, CancellationToken cancellationToken);

    /// <summary>
    /// Reads normalized dataset records from the content stream.
    /// </summary>
    /// <param name="datasetId">Identifier to assign to each parsed record.</param>
    /// <param name="content">Readable stream containing dataset file content.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Asynchronous sequence of parsed records.</returns>
    IAsyncEnumerable<DatasetRecord> ReadRecordsAsync(
        string datasetId,
        Stream content,
        CancellationToken cancellationToken);

    /// <summary>
    /// Parses dataset file content into memory. Intended for tests and small utility flows.
    /// </summary>
    /// <param name="content">Readable stream containing dataset file content.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Parsed dataset columns and records.</returns>
    Task<ParsedDataset> ParseAsync(Stream content, CancellationToken cancellationToken);
}
