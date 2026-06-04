using System.ComponentModel.DataAnnotations;

namespace BDFleVi.Application.Contracts.Auth;

public sealed record LoginRequest(
    [Required]
    [EmailAddress]
    string Email,
    [Required]
    string Password);
