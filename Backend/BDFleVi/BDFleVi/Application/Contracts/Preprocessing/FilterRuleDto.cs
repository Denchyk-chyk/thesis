using System.ComponentModel.DataAnnotations;

namespace BDFleVi.Application.Contracts.Preprocessing;

public sealed record FilterRuleDto(
    [Required]
    string Column,
    [Required]
    string Operator,
    [Required]
    string? Value);
