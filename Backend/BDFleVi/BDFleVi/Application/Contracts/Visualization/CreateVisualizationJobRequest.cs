using System.ComponentModel.DataAnnotations;
using BDFleVi.Application.Contracts.Preprocessing;

namespace BDFleVi.Application.Contracts.Visualization;

public sealed record CreateVisualizationJobRequest(
    [Required]
    string DatasetId,
    [Required]
    PreprocessingOptionsDto Options);
