namespace BDFleVi.Application.Contracts.Preprocessing;

public sealed record FilterRuleDto(
    string Column,
    string Operator,
    string? Value);
