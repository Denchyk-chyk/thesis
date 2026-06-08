using System.ComponentModel.DataAnnotations;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Contracts.Preprocessing;

public sealed record PreprocessingOptionsDto(
    NullHandlingMode NullHandlingMode,
    NormalizationMode NormalizationMode,
    [Range(1, int.MaxValue)]
    int BinSize,
    [Required]
    string XAxisColumn,
    [Required]
    string YAxisColumn,
    [Required]
    IReadOnlyCollection<FilterRuleDto> Filters)
{
    public AggregationMethod AggregationMethod { get; init; } = AggregationMethod.Average;

    public IReadOnlyCollection<string> YAxisColumns { get; init; } = [];

    public string? CategoryColumn { get; init; }

    public string ChartType { get; init; } = "line";

    public string StreamingStrategy { get; init; } = StreamingStrategies.OverviewFirst;
}
