using System.ComponentModel.DataAnnotations;

namespace BDFleVi.Application.Contracts.Auth;

public sealed record RegisterRequest(
    [Required]
    [EmailAddress]
    string Email,
    [Required]
    [MinLength(8)]
    string Password,
    [Required]
    string DisplayName);
