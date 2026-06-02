using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Contracts.Preprocessing;

public sealed record PreprocessingOptionsDto(
    NullHandlingMode NullHandlingMode,
    NormalizationMode NormalizationMode,
    int BinSize,
    string XAxisColumn,
    string YAxisColumn,
    IReadOnlyCollection<FilterRuleDto> Filters);
